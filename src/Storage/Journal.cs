using System.Text.Json;
using Microsoft.Data.Sqlite;
using Nagi.Core;

namespace Nagi.Storage;

public sealed record ChunkIndex(long First, int Count, string Digest, long StartMs, long EndMs);
public sealed record Recovery(int Runs, int Reindexed, int Failed);

/// <summary>Single recording writer with independent, short-lived WAL readers. Runtime data never
/// lives below the static web root. The mode is locked to one dedicated subdirectory.</summary>
public sealed partial class Journal : IDisposable
{
    private readonly string connection;
    private readonly FileStream lease;
    private readonly object challengeLock = new();
    private volatile bool armed;
    private string? liveId;
    public string Root { get; }
    public CaptureMode Mode { get; }
    public long AvailableBytes => new DriveInfo(Path.GetPathRoot(Root)!).AvailableFreeSpace;

    public Journal(string directory, CaptureMode mode)
    {
        Root = Path.Combine(Path.GetFullPath(directory), mode.ToString().ToLowerInvariant());
        Mode = mode;
        Directory.CreateDirectory(Root);
        lease = new FileStream(Path.Combine(Root, "writer.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            connection = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(Root, "nagi.sqlite"), DefaultTimeout = 5, Pooling = true,
                Mode = SqliteOpenMode.ReadWriteCreate
            }.ToString();
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode=WAL;
                PRAGMA synchronous=FULL;
                CREATE TABLE IF NOT EXISTS games(id TEXT PRIMARY KEY);
                CREATE TABLE IF NOT EXISTS vehicles(game TEXT, name TEXT, PRIMARY KEY(game,name));
                CREATE TABLE IF NOT EXISTS tracks(id TEXT PRIMARY KEY, game TEXT, name TEXT, layout TEXT);
                CREATE TABLE IF NOT EXISTS sessions(
                  id TEXT PRIMARY KEY, game TEXT, car TEXT, track TEXT, layout TEXT, reference_key TEXT,
                  start_ms INTEGER, end_ms INTEGER, payload TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS sessions_time ON sessions(start_ms);
                CREATE INDEX IF NOT EXISTS comparison ON sessions(reference_key);
                CREATE TABLE IF NOT EXISTS chunks(
                  session_id TEXT, seq INTEGER, n INTEGER, digest TEXT, start_ms INTEGER, end_ms INTEGER,
                  PRIMARY KEY(session_id,seq), FOREIGN KEY(session_id) REFERENCES sessions(id));
                CREATE TABLE IF NOT EXISTS sidecars(
                  session_id TEXT, seq INTEGER, digest TEXT NOT NULL, PRIMARY KEY(session_id,seq),
                  FOREIGN KEY(session_id,seq) REFERENCES chunks(session_id,seq));
                CREATE TABLE IF NOT EXISTS laps(
                  id TEXT PRIMARY KEY, session_id TEXT, number INTEGER, day TEXT, end_ms INTEGER, ms INTEGER,
                  verdict TEXT, credited INTEGER NOT NULL, payload TEXT NOT NULL, UNIQUE(session_id,number),
                  FOREIGN KEY(session_id) REFERENCES sessions(id));
                CREATE INDEX IF NOT EXISTS lap_day ON laps(day);
                CREATE INDEX IF NOT EXISTS credits ON laps(credited);
                CREATE TABLE IF NOT EXISTS events(session_id TEXT, utc_ms INTEGER, payload TEXT);
                CREATE INDEX IF NOT EXISTS events_session ON events(session_id,utc_ms);
                CREATE TABLE IF NOT EXISTS activity(session_id TEXT, day TEXT, drive_ms INTEGER, distance_m REAL,
                  PRIMARY KEY(session_id,day));
                CREATE TABLE IF NOT EXISTS routes(track_id TEXT PRIMARY KEY, payload TEXT);
                CREATE TABLE IF NOT EXISTS challenges(id INTEGER PRIMARY KEY CHECK(id=1), created_ms INTEGER, target INTEGER, rule TEXT NOT NULL DEFAULT 'ValidOnly');
                CREATE TABLE IF NOT EXISTS video_links(session_id TEXT, file_ref TEXT, platform TEXT, stream_url TEXT,
                  replay_url TEXT, start_utc_ms INTEGER, end_utc_ms INTEGER, offset_ms INTEGER,
                  FOREIGN KEY(session_id) REFERENCES sessions(id));
                PRAGMA user_version = 1;
                """;
            cmd.ExecuteNonQuery();
            using var cols = Command(db, null, "PRAGMA table_info(challenges)");
            bool hasRule = false;
            using (var reader = cols.ExecuteReader())
                while (reader.Read())
                    if (reader.GetString(1) == "rule") hasRule = true;
            if (!hasRule) Execute(db, null, "ALTER TABLE challenges ADD COLUMN rule TEXT NOT NULL DEFAULT 'ValidOnly'");
        }
        catch { lease.Dispose(); throw; }
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        Execute(db, null, "PRAGMA foreign_keys=ON; PRAGMA synchronous=FULL;");
        return db;
    }

    private static SqliteCommand Command(SqliteConnection db, SqliteTransaction? tx, string sql, params object?[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + i, args[i] ?? DBNull.Value);
        return cmd;
    }

    private static int Execute(SqliteConnection db, SqliteTransaction? tx, string sql, params object?[] args)
    {
        using var cmd = Command(db, tx, sql, args);
        return cmd.ExecuteNonQuery();
    }

    private static string Encode<T>(T data) => JsonSerializer.Serialize(data, Wire.Json);

    public string Folder(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _)) throw new ArgumentException("Invalid session");
        return Path.Combine(Root, "runs", id);
    }

    public string FileFor(string id, long sequence, bool parquet = false) =>
        Path.Combine(Folder(id), $"{sequence:D12}." + (parquet ? "parquet" : "nagi"));

    public Run Begin(string id, SessionInfo info, string source, long utc)
    {
        lock (challengeLock)
        {
            if (liveId != null) throw new InvalidOperationException("Session already running");
            var run = new Run(id, info, source, Mode, utc,
                armed && Mode == CaptureMode.Practice && source == Wire.Evo && ChallengeRules.Eligible(info));
            Directory.CreateDirectory(Folder(id));
            using var db = Open();
            using var tx = db.BeginTransaction();
            Execute(db, tx, "INSERT OR IGNORE INTO games VALUES($0)", info.Game);
            if (info.Car != null) Execute(db, tx, "INSERT OR IGNORE INTO vehicles VALUES($0,$1)", info.Game, info.Car);
            Execute(db, tx, "INSERT OR IGNORE INTO tracks VALUES($0,$1,$2,$3)",
                info.TrackKey, info.Game, info.Track, info.Layout);
            Execute(db, tx, "INSERT INTO sessions VALUES($0,$1,$2,$3,$4,$5,$6,NULL,$7)",
                id, info.Game, info.Car, info.Track, info.Layout, info.ReferenceKey, utc, Encode(run));
            tx.Commit();
            liveId = id;
            return run;
        }
    }

    public async Task CommitAsync(Batch batch)
    {
        var run = batch.Run;
        if (run.Mode != Mode || liveId != run.Id) throw new InvalidOperationException("Inactive recording");
        if (batch.Frames.Length > 0)
        {
            long seq = batch.Frames[0].Sequence;
            var path = FileFor(run.Id, seq);
            var digest = ChunkFile.Write(path, batch);
            // L0 remains readable even if power fails while building the normalized sidecar.
            await Columns.WriteAsync(FileFor(run.Id, seq, true), run, [batch.Frames]);
            Index(batch, digest);
        }
        else Index(batch, null);
        if (run.EndMs != null)
            lock (challengeLock) liveId = null;
    }

    private void Index(Batch batch, string? digest)
    {
        var run = batch.Run;
        if (run.Mode != Mode) throw new InvalidDataException("Mode mismatch");
        using var db = Open();
        using var tx = db.BeginTransaction();
        if (batch.Frames.Length != 0)
        {
            var first = batch.Frames[0];
            using var count = Command(db, tx, "SELECT COALESCE(MAX(seq+n),0) FROM chunks WHERE session_id=$0", run.Id);
            long expected = Convert.ToInt64(count.ExecuteScalar());
            if (expected != first.Sequence || run.Frames != expected + batch.Frames.Length)
                throw new InvalidDataException("Gap or duplicate in journal");
            Execute(db, tx, "INSERT INTO chunks VALUES($0,$1,$2,$3,$4,$5)",
                run.Id, first.Sequence, batch.Frames.Length, digest, first.Raw.UtcMs, batch.Frames[^1].Raw.UtcMs);
            Execute(db, tx, "INSERT INTO sidecars VALUES($0,$1,$2)", run.Id, first.Sequence,
                FileDigest(FileFor(run.Id, first.Sequence, true)));
        }
        foreach (var l in batch.Laps)
        {
            bool eligible = run.Challenge && run.Source == Wire.Evo && Mode == CaptureMode.Practice &&
                ChallengeRules.Eligible(run.Info) && l.TimeMs is > 0;
            // Preserve legacy integer codes. Only 1 means official credit. Code 2 is training evidence.
            int creditCode = !eligible ? 0
                : l.Verdict == Verdict.Valid ? 1
                : l.Verdict == Verdict.Invalid && l.FullLap ? 2
                : 0;
            if (l.RunId != run.Id || l.Id != $"{run.Id}-{l.Number}" || (l.Credited && creditCode == 0))
                throw new InvalidDataException("Invalid lap relationship or challenge attribution");
            Execute(db, tx, "INSERT INTO laps VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8)", l.Id, run.Id,
                l.Number, LocalDay.Of(l.EndMs), l.EndMs, l.TimeMs, l.Verdict.ToString(), creditCode, Encode(l));
        }
        foreach (var e in batch.Events)
            Execute(db, tx, "INSERT INTO events VALUES($0,$1,$2)", run.Id, e.UtcMs, Encode(e));
        foreach (var d in batch.Activity)
            Execute(db, tx, """
                INSERT INTO activity VALUES($0,$1,$2,$3)
                ON CONFLICT(session_id,day) DO UPDATE SET drive_ms=drive_ms+excluded.drive_ms,
                distance_m=distance_m+excluded.distance_m
                """, run.Id, d.Day, d.DriveMs, d.DistanceM);
        if (batch.Route != null && run.Info.Track != null)
            Execute(db, tx, "INSERT OR REPLACE INTO routes VALUES($0,$1)", run.Info.TrackKey, Encode(batch.Route));
        Execute(db, tx, "UPDATE sessions SET end_ms=$1,payload=$2 WHERE id=$0", run.Id, run.EndMs, Encode(run));
        tx.Commit();
    }

    public Challenge ChallengeState()
    {
        using var db = Open();
        using var meta = Command(db, null, "SELECT rule FROM challenges WHERE id=1");
        var rawRule = meta.ExecuteScalar();
        bool created = rawRule != null && rawRule != DBNull.Value;
        var rule = created && Enum.TryParse<ChallengeRule>(Convert.ToString(rawRule), out var parsed)
            ? parsed : ChallengeRule.ValidOnly;
        using var cmd = Command(db, null, """
            SELECT
              COALESCE(SUM(CASE WHEN credited=1 THEN 1 ELSE 0 END), 0),
              COALESCE(SUM(CASE WHEN credited IN (1,2) THEN 1 ELSE 0 END), 0),
              MIN(CASE WHEN credited=1 THEN ms END),
              MIN(CASE WHEN credited IN (1,2) THEN ms END)
            FROM laps WHERE credited IN (1,2)
            """);
        using var row = cmd.ExecuteReader();
        row.Read();
        int validCount = row.GetInt32(0);
        int completedCount = row.GetInt32(1);
        int? validBest = row.IsDBNull(2) ? null : row.GetInt32(2);
        int? completedBest = row.IsDBNull(3) ? null : row.GetInt32(3);
        return new(created, armed, validCount, validBest, ChallengeRules.Target, rule,
            validCount, completedCount, completedBest);
    }

    public Challenge SetChallenge(string action)
    {
        lock (challengeLock)
        {
            if (Mode != CaptureMode.Practice || liveId != null)
                throw new InvalidOperationException("Only available between real sessions");
            if (action == "create")
            {
                using var db = Open();
                Execute(db, null, "INSERT OR IGNORE INTO challenges(id,created_ms,target,rule) VALUES(1,$0,$1,$2)",
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ChallengeRules.Target, nameof(ChallengeRule.ValidOnly));
            }
            else if (action == "start" && ChallengeState().Created) armed = true;
            else if (action == "pause") armed = false;
            else if (action is "rule-completed" or "rule-valid")
            {
                if (!ChallengeState().Created)
                    throw new InvalidOperationException("Create the challenge before changing rule");
                using var db = Open();
                Execute(db, null, "UPDATE challenges SET rule=$0 WHERE id=1",
                    action == "rule-completed" ? nameof(ChallengeRule.Completed) : nameof(ChallengeRule.ValidOnly));
            }
            else throw new InvalidOperationException("Create the challenge before arming");
            return ChallengeState();
        }
    }

    public void Dispose() => lease.Dispose();
}
