using System.Text.Json;
using Nagi.Core;

namespace Nagi.Storage;

public sealed partial class Journal
{
    private List<T> Query<T>(string sql, params object?[] args)
    {
        using var db = Open();
        using var cmd = Command(db, null, sql, args);
        using var row = cmd.ExecuteReader();
        List<T> list = [];
        while (row.Read())
            list.Add(JsonSerializer.Deserialize<T>(row.GetString(0), Wire.Json)
                     ?? throw new InvalidDataException("Missing index payload"));
        return list;
    }

    private List<Lap> QueryLaps(string sql, params object?[] args)
    {
        using var db = Open();
        using var cmd = Command(db, null, sql, args);
        using var row = cmd.ExecuteReader();
        List<Lap> list = [];
        while (row.Read())
        {
            var lap = JsonSerializer.Deserialize<Lap>(row.GetString(0), Wire.Json)
                      ?? throw new InvalidDataException("Missing index payload");
            int code = row.GetInt32(1);
            bool credited = code == 1 && lap.Verdict == Verdict.Valid;
            list.Add(lap.Credited == credited ? lap : lap with { Credited = credited });
        }
        return list;
    }

    public Run? Session(string id) => Query<Run>("SELECT payload FROM sessions WHERE id=$0", id).FirstOrDefault();
    public Lap? FindLap(string id) => QueryLaps("SELECT payload, credited FROM laps WHERE id=$0", id).FirstOrDefault();
    public List<Lap> Laps(string id) => QueryLaps("SELECT payload, credited FROM laps WHERE session_id=$0 ORDER BY number", id);
    public List<LapEvent> Events(string id) => Query<LapEvent>("SELECT payload FROM events WHERE session_id=$0 ORDER BY rowid", id);
    public Route? Track(SessionInfo info) => info.Track == null ? null :
        Query<Route>("SELECT payload FROM routes WHERE track_id=$0", info.TrackKey).FirstOrDefault();
    public List<Lap> Credits()
    {
        var rule = ChallengeState().Rule;
        var sql = rule == ChallengeRule.Completed
            ? "SELECT payload, credited FROM laps WHERE credited IN (1,2) ORDER BY end_ms DESC"
            : "SELECT payload, credited FROM laps WHERE credited=1 ORDER BY end_ms DESC";
        return QueryLaps(sql);
    }
    public List<Run> History(string? date = null, string? game = null, string? car = null, string? track = null) =>
        Query<Run>("""
            SELECT payload FROM sessions WHERE
              ($0 IS NULL OR date(start_ms/1000,'unixepoch','localtime')=$0
                OR EXISTS(SELECT 1 FROM activity WHERE session_id=sessions.id AND day=$0))
              AND ($1 IS NULL OR game=$1) AND ($2 IS NULL OR car=$2) AND ($3 IS NULL OR track=$3)
              ORDER BY start_ms DESC
            """, date, game, car, track);

    public List<LapPeer> PeerLaps(Lap lap, Run? run)
    {
        if (run == null) return [];
        using var db = Open();
        using var cmd = Command(db, null, """
            SELECT l.id, l.session_id, l.number, l.end_ms, l.ms, l.verdict
            FROM laps l JOIN sessions s ON s.id = l.session_id
            WHERE s.reference_key = $0 AND l.id != $1 AND l.ms > 0 AND l.verdict IN ('Valid','Invalid')
            ORDER BY CASE WHEN l.verdict = 'Valid' THEN 0 ELSE 1 END, l.ms ASC, l.end_ms DESC
            LIMIT 30
            """, run.Info.ReferenceKey, lap.Id);
        using var r = cmd.ExecuteReader();
        List<LapPeer> list = [];
        int? bestValid = null;
        while (r.Read())
        {
            var verdict = Enum.TryParse<Verdict>(r.GetString(5), out var v) ? v : Verdict.Pending;
            int ms = r.GetInt32(4);
            bool isBest = verdict == Verdict.Valid && (bestValid == null || ms == bestValid);
            if (isBest) bestValid = ms;
            list.Add(new(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt64(3), ms, verdict,
                r.GetString(1) == lap.RunId, isBest));
        }
        return list;
    }

    public List<ProgressionPoint> Progression(string? date = null, string? game = null, string? car = null, string? track = null)
    {
        using var db = Open();
        using var cmd = Command(db, null, """
            SELECT l.id, l.session_id, l.number, l.end_ms, l.ms, l.verdict, s.game, s.car, s.track, s.layout
            FROM laps l JOIN sessions s ON s.id = l.session_id
            WHERE l.ms > 0 AND l.verdict IN ('Valid','Invalid')
              AND ($0 IS NULL OR l.day = $0)
              AND ($1 IS NULL OR s.game = $1)
              AND ($2 IS NULL OR s.car = $2)
              AND ($3 IS NULL OR s.track = $3)
            ORDER BY l.end_ms DESC
            LIMIT 300
            """, date, game, car, track);
        using var r = cmd.ExecuteReader();
        List<ProgressionPoint> list = [];
        while (r.Read())
        {
            var verdict = Enum.TryParse<Verdict>(r.GetString(5), out var v) ? v : Verdict.Pending;
            list.Add(new(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetInt64(3), r.GetInt32(4), verdict,
                r.GetString(6), r.IsDBNull(7) ? null : r.GetString(7),
                r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9)));
        }
        list.Reverse();
        return list;
    }

    public List<ChunkIndex> Chunks(string id)
    {
        using var db = Open();
        using var cmd = Command(db, null,
            "SELECT seq,n,digest,start_ms,end_ms FROM chunks WHERE session_id=$0 ORDER BY seq", id);
        using var reader = cmd.ExecuteReader();
        List<ChunkIndex> list = [];
        while (reader.Read())
            list.Add(new(reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2), reader.GetInt64(3), reader.GetInt64(4)));
        return list;
    }

    public IEnumerable<TimedFrame[]> Read(string id, Func<Snapshot, Sample> decode, long start = 0, long stop = long.MaxValue)
    {
        foreach (var ix in Chunks(id))
        {
            if (ix.First > stop) yield break;
            if (ix.First + ix.Count <= start) continue;
            var raw = ChunkFile.Read(FileFor(id, ix.First), ix.Digest);
            if (raw.Header.Session.Id != id || raw.Header.FirstSequence != ix.First)
                throw new InvalidDataException("Chunk does not belong to session");
            yield return raw.Frames.Where(f => f.Sequence >= start && f.Sequence <= stop)
                .Select(f => new TimedFrame(f.Sequence, f.Lap, f.Raw, decode(f.Raw))).ToArray();
        }
    }

    public Statistics Statistics(SessionInfo? info, string? session, long utcMs)
    {
        string today = LocalDay.Of(utcMs);
        using var db = Open();
        Totals TotalsFor(string? day)
        {
            using var cmd = Command(db, null, """
                SELECT COUNT(*),COALESCE(SUM(verdict='Valid'),0),
                    (SELECT COALESCE(SUM(distance_m),0) FROM activity WHERE $0 IS NULL OR day=$0),
                    (SELECT COALESCE(SUM(drive_ms),0) FROM activity WHERE $0 IS NULL OR day=$0)
                FROM laps WHERE verdict!='Incomplete' AND ($0 IS NULL OR day=$0)
                """, day);
            using var row = cmd.ExecuteReader();
            row.Read();
            return new(row.GetInt32(0), row.GetInt32(1), row.GetDouble(2), row.GetInt64(3));
        }
        string? key = info?.Identified == true ? info.ReferenceKey : null;
        using var best = Command(db, null, """
            SELECT MIN(CASE WHEN l.day=$0 AND s.reference_key=$1 THEN l.ms END),
              MIN(CASE WHEN s.reference_key=$1 THEN l.ms END),
              MIN(CASE WHEN l.session_id=$2 THEN l.ms END),
              MIN(json_extract(l.payload,'$.sectors[0]')) FILTER(WHERE s.reference_key=$1),
              MIN(json_extract(l.payload,'$.sectors[1]')) FILTER(WHERE s.reference_key=$1),
              MIN(json_extract(l.payload,'$.sectors[2]')) FILTER(WHERE s.reference_key=$1)
            FROM laps l JOIN sessions s ON s.id=l.session_id
            WHERE l.verdict='Valid' AND (s.reference_key=$1 OR l.session_id=$2)
            """, today, key, session);
        using var reader = best.ExecuteReader();
        reader.Read();
        int? Val(int i) => reader.IsDBNull(i) ? null : reader.GetInt32(i);
        int?[] sectors = [Val(3), Val(4), Val(5)];
        var dayBest = Val(0); var historyBest = Val(1); var sessionBest = Val(2);
        reader.Close();
        var last = Query<Lap>(
            "SELECT payload FROM laps WHERE session_id=$0 AND verdict!='Incomplete' ORDER BY number DESC LIMIT 1",
            session).FirstOrDefault();
        return new(TotalsFor(today), TotalsFor(null), dayBest, historyBest, sessionBest,
            last?.TimeMs, last?.DeltaMs, sectors, last?.Sectors ?? new int?[3],
            sectors.All(s => s != null) ? sectors.Sum() : null, ChallengeState());
    }

    public async Task<Recovery> RecoverAsync(Func<Snapshot, Sample> decode)
    {
        int recovered = 0, reindexed = 0, failed = 0;
        var pending = Query<Run>("SELECT payload FROM sessions WHERE end_ms IS NULL");
        foreach (var session in pending)
        {
            var latest = session;
            var indexed = Chunks(session.Id);
            long lastMs = indexed.LastOrDefault()?.EndMs ?? session.StartMs;
            bool corrupt = false;
            if (Directory.Exists(Folder(session.Id)))
            {
                foreach (var file in Directory.EnumerateFiles(Folder(session.Id), "*.nagi").Order(StringComparer.Ordinal))
                {
                    if (!long.TryParse(Path.GetFileNameWithoutExtension(file), out long seq) || seq < latest.Frames) continue;
                    try
                    {
                        var chunk = ChunkFile.Read(file);
                        var h = chunk.Header;
                        if (h.Session.Id != session.Id || h.Session.Info != session.Info || h.Session.Source != session.Source ||
                            h.Session.Challenge != session.Challenge || h.Session.StartMs != session.StartMs ||
                            h.FirstSequence != seq || seq != latest.Frames || h.Session.Mode != Mode)
                            throw new InvalidDataException("Unexpected recovery record");
                        var frames = chunk.Frames.Select(f => new TimedFrame(f.Sequence, f.Lap, f.Raw, decode(f.Raw))).ToArray();
                        await Columns.WriteAsync(FileFor(session.Id, seq, true), session, [frames]);
                        Index(new(h.Session, frames, h.Laps, h.Events, h.Route, h.Activity), chunk.Digest);
                        lastMs = frames[^1].Raw.UtcMs;
                        latest = h.Session;
                        reindexed++;
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or ArgumentException)
                    {
                        corrupt = true; failed++;
                        break;
                    }
                }
            }
            if (latest.EndMs == null)
            {
                var reason = corrupt ? "IntegrityError" : "Recovered";
                using var db = Open();
                using var tx = db.BeginTransaction();
                Execute(db, tx, "UPDATE sessions SET end_ms=$1,payload=$2 WHERE id=$0", session.Id, lastMs,
                    Encode(latest with { EndMs = lastMs, EndReason = reason }));
                Execute(db, tx, "INSERT INTO events VALUES($0,$1,$2)", session.Id, lastMs,
                    Encode(new LapEvent(lastMs, reason, latest.Laps + 1)));
                tx.Commit();
            }
            recovered++;
        }
        lock (challengeLock) liveId = null;
        return new(recovered, reindexed, failed);
    }
}
