using Microsoft.Data.Sqlite;
using Nagi.Core;
using Nagi.GameAdapters;
using Nagi.Storage;
using Parquet;
using static Nagi.Checks.Test;
using static Nagi.Checks.Synthetic;

namespace Nagi.Checks;

internal static class StorageChecks
{
    public static string Temp() => Path.Combine(AppContext.BaseDirectory, "test-results", Guid.NewGuid().ToString("N"));
    private const long Origin = 1800000000000;
    public static Reading Frame(int i, bool invalid = false, long offset = 0)
    {
        var r = Evo() with { UtcMs = Origin + offset + 100 * i, MonoUs = 100000L * i };
        I(r.Physics, 0, i); I(r.Graphics, 0, i);
        int lap = i / 120;
        double pos = i % 120 / 120d;
        F(r.Graphics, 1244, (float)pos);
        I(r.Graphics, 188, (i % 120) * 100); I(r.Graphics, 2384, lap);
        I(r.Graphics, 2396, lap > 0 ? (invalid ? 11960 : 12000) : 0); I(r.Graphics, 2400, 0);
        F(r.Graphics, 3136, (float)(100 * Math.Cos(Math.Tau * pos)));
        F(r.Graphics, 3144, (float)(100 * Math.Sin(Math.Tau * pos)));
        if (invalid && i == 50) r.Graphics[3121] = 0;
        return new(r, Kunos.Decode(r));
    }

    public static void All()
    {
        Run("Private chunks, typed Parquet, CSV, filters, cache, WAL and challenge restart", () =>
        {
            string root = Temp();
            string id;
            var info = Frame(0).Data.Info;
            using (var db = new Journal(root, CaptureMode.Practice))
            {
                Throws<IOException>(() => new Journal(root, CaptureMode.Practice));
                Throws<InvalidOperationException>(() => db.SetChallenge("start"));
                Is(db.SetChallenge("create").Created, "create challenge");
                Is(db.SetChallenge("start").Armed, "arm challenge");
                var writer = new Recorder(db);
                for (int i = 0; i < 131; i++) writer.AddAsync(Frame(i)).GetAwaiter().GetResult();
                Throws<InvalidOperationException>(() => db.SetChallenge("pause"));
                id = writer.Session!.Id;
                writer.EndAsync("Test").GetAwaiter().GetResult();
                Equal(1, db.ChallengeState().Count);
                Equal(1, db.History(LocalDay.Of(Origin), "ACEVO", info.Car, info.Track).Count);
                Equal(0, db.History(car: "unrelated").Count);
                Equal(2, db.Laps(id).Count);
                Equal(1, db.Credits().Count);
                Equal(131L, db.Session(id)?.Frames);
                var groups = db.Read(id, Kunos.Decode).ToList();
                Equal(131, groups.Sum(g => g.Length));
                Equal(19, db.Read(id, Kunos.Decode, 105, 123).Sum(g => g.Length));
                Is(groups[0][8].Raw.Graphics.SequenceEqual(Frame(8).Raw.Graphics), "lossless raw");
                Is(db.Track(info) is { Complete: true }, "stored map");
                CheckParquet(db.FileFor(id, 0, true)).GetAwaiter().GetResult();
                using var csv = new MemoryStream();
                Columns.CsvAsync(csv, db.Session(id)!, groups, default).GetAwaiter().GetResult();
                var text = System.Text.Encoding.UTF8.GetString(csv.ToArray());
                Equal(132, text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
                Is(text.Contains("tyreCoreFL") && text.Contains("188.25"), "CSV export");
                var totals = db.Statistics(info, id, Origin);
                Equal(1, totals.Today.Laps);
                Equal(12000, totals.PersonalBest); Equal(12000, totals.TodayBest);
                Equal(12000, totals.SessionBest);
                Equal(0, db.Statistics(info, id, Origin + 86400000).Today.Laps);
                Is(db.Statistics(info with { Car = "Another" }, null, Origin).PersonalBest == null, "PB by car");
                Is(db.Statistics(info with { Layout = "Short" }, null, Origin).PersonalBest == null, "PB by layout");
                Is(db.Statistics(info with { Game = Wire.Ac }, null, Origin).PersonalBest == null, "PB by game");
                using var conn = new SqliteConnection($"Data Source={Path.Combine(db.Root, "nagi.sqlite")}");
                conn.Open();
                using var cmd = conn.CreateCommand(); cmd.CommandText = "PRAGMA journal_mode";
                Equal("wal", (string)cmd.ExecuteScalar()!);
                cmd.CommandText = "PRAGMA integrity_check"; Equal("ok", (string)cmd.ExecuteScalar()!);
            }

            using var again = new Journal(root, CaptureMode.Practice);
            Equal(0, again.RecoverAsync(Kunos.Decode).Result.Runs);
            Equal(12000, again.Statistics(info, null, Origin).PersonalBest);
            Is(!again.ChallengeState().Armed, "restart defaults to practice");
            var plain = new Recorder(again);
            for (int i = 0; i < 130; i++) plain.AddAsync(Frame(i, offset: 20000)).GetAwaiter().GetResult();
            plain.EndAsync("Practice").GetAwaiter().GetResult();
            again.SetChallenge("start");
            var bad = new Recorder(again);
            for (int i = 0; i < 130; i++) bad.AddAsync(Frame(i, true, 40000)).GetAwaiter().GetResult();
            string badId = bad.Session!.Id;
            bad.EndAsync("Bad").GetAwaiter().GetResult();
            Equal(1, again.ChallengeState().Count);
            Equal(ChallengeRule.ValidOnly, again.ChallengeState().Rule);
            Equal(1, again.ChallengeState().ValidCount);
            Equal(2, again.ChallengeState().CompletedCount);
            Equal(Verdict.Invalid, again.Laps(badId)[0].Verdict);
            Is(!again.Laps(badId)[0].Credited, "cut lap excluded under ValidOnly");
            Equal(130, again.Read(badId, Kunos.Decode).Sum(g => g.Length));

            // Verify peer-lap lookup (same reference_key, valid PB first, self excluded) and progression series
            var badLap = again.Laps(badId)[0];
            var badRun = again.Session(badId);
            var peers = again.PeerLaps(badLap, badRun);
            Equal(2, peers.Count);
            Is(peers.All(p => p.Id != badLap.Id), "self excluded from peers");
            Equal(Verdict.Valid, peers[0].Verdict);
            Equal(12000, peers[0].TimeMs);
            var prog = again.Progression(game: "ACEVO", car: info.Car, track: info.Track);
            Equal(3, prog.Count);
            Is(prog[0].EndMs <= prog[1].EndMs && prog[1].EndMs <= prog[2].EndMs, "progression sorted chronologically");
            Equal(0, again.Progression(car: "unrelated").Count);

            var switched = again.SetChallenge("rule-completed");
            Equal(ChallengeRule.Completed, switched.Rule);
            Equal(1, switched.Count);
            Equal(12000, switched.BestMs);
            Equal(11960, switched.CompletedBestMs);
            Equal(12000, again.Statistics(info, badId, Origin).PersonalBest);
            Equal(1, switched.ValidCount);
            Equal(2, switched.CompletedCount);
            Equal(2, again.Credits().Count);
            Is(!again.Laps(badId)[0].Credited, "invalid result has no official credit in either view");
            Equal(1, again.Credits().Count(l => l.Credited));
            Equal(Verdict.Invalid, again.Laps(badId)[0].Verdict);
            again.Dispose();

            using var persisted = new Journal(root, CaptureMode.Practice);
            Equal(ChallengeRule.Completed, persisted.ChallengeState().Rule);
            Equal(1, persisted.ChallengeState().Count);
            Equal(11960, persisted.ChallengeState().CompletedBestMs);
            Equal(12000, persisted.ChallengeState().BestMs);
            Equal(1, persisted.ChallengeState().ValidCount);
            Equal(2, persisted.ChallengeState().CompletedCount);
            Is(!persisted.ChallengeState().Armed, "restart keeps rule but disarms");
            var backToValid = persisted.SetChallenge("rule-valid");
            Equal(ChallengeRule.ValidOnly, backToValid.Rule);
            Equal(1, backToValid.Count);
            Equal(1, persisted.Credits().Count);
            Is(!persisted.Laps(badId)[0].Credited, "cut lap excluded after switching back");

            using var demo = new Journal(root, CaptureMode.Demo);
            Equal(0, demo.History().Count);
            Throws<InvalidOperationException>(() => demo.SetChallenge("create"));
            using var replay = new Journal(root, CaptureMode.Replay);
            Equal(0, replay.History().Count);
            Throws<InvalidOperationException>(() => replay.SetChallenge("start"));
            Throws<ArgumentException>(() => persisted.Folder("../outside"));
        });

        Run("Legacy challenges table without rule column migrates cleanly", () =>
        {
            string root = Temp();
            string practiceDir = Path.Combine(root, "practice");
            Directory.CreateDirectory(practiceDir);
            using (var conn = new SqliteConnection($"Data Source={Path.Combine(practiceDir, "nagi.sqlite")}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE challenges(id INTEGER PRIMARY KEY CHECK(id=1), created_ms INTEGER, target INTEGER);
                    INSERT INTO challenges VALUES(1, 1800000000000, 1000);
                    """;
                cmd.ExecuteNonQuery();
            }
            using var migrated = new Journal(root, CaptureMode.Practice);
            var st = migrated.ChallengeState();
            Is(st.Created, "legacy challenge preserved");
            Equal(ChallengeRule.ValidOnly, st.Rule);
            Equal(ChallengeRule.Completed, migrated.SetChallenge("rule-completed").Rule);
        });

        Run("Recovery between raw rename and index, digest rejection and idempotence", () =>
        {
            string root = Temp();
            var first = Frame(0);
            string id = Guid.NewGuid().ToString("N");
            using (var journal = new Journal(root, CaptureMode.Practice))
            {
                var run = journal.Begin(id, first.Data.Info, Wire.Evo, Origin) with { Frames = 1 };
                var batch = new Batch(run, [new(0, 1, first.Raw, first.Data)], [], [], null, []);
                ChunkFile.Write(journal.FileFor(id, 0), batch);
                File.WriteAllBytes(journal.FileFor(id, 1) + ".tmp", [1, 2, 3]);
            }
            using var recovered = new Journal(root, CaptureMode.Practice);
            Equal(new Recovery(1, 1, 0), recovered.RecoverAsync(Kunos.Decode).Result);
            Equal("Recovered", recovered.Session(id)?.EndReason);
            Equal(1, recovered.Read(id, Kunos.Decode).Count());
            Equal(0, recovered.RecoverAsync(Kunos.Decode).Result.Runs);
            var path = recovered.FileFor(id, 0);
            var corrupt = File.ReadAllBytes(path); corrupt[^1] ^= 1;
            File.WriteAllBytes(path + ".corrupt", corrupt);
            Throws<InvalidDataException>(() => ChunkFile.Read(path + ".corrupt"));
            File.WriteAllBytes(path + ".truncated", corrupt[..50]);
            Throws<InvalidDataException>(() => ChunkFile.Read(path + ".truncated"));
            Equal(0, recovered.ChallengeState().Count);
        });
    }

    private static async Task CheckParquet(string file)
    {
        await using var reader = await ParquetReader.CreateAsync(file);
        var fields = reader.Schema.GetDataFields();
        Is(fields.Length > 100, "flattened normalized schema");
        using var group = reader.OpenRowGroupReader(0);
        var speed = new double?[group.RowCount];
        await group.ReadAsync<double>(fields.Single(f => f.Name == "speed"), speed.AsMemory());
        Equal(188.25, speed[0]);
        var missing = new double?[group.RowCount];
        await group.ReadAsync<double>(fields.Single(f => f.Name == "wearFL"), missing.AsMemory());
        Is(missing.All(t => t == null), "Parquet nulls");
    }
}
