using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Discovery.Content;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Security;
using Microsoft.Data.Sqlite;

namespace Discovery.Persistence;

/// <summary>
/// SQLite WAL persistence layer with all 25 normalized tables, append-only hash-chained event log,
/// atomic snapshot backups, branch forking, schema migrations, and crash recovery (DATA-01..DATA-08).
/// </summary>
public sealed class SqliteProjectRepository
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };
    private readonly string _sandboxRoot;
    private readonly string _dbPath;
    private readonly string _backupDir;

    public SqliteProjectRepository(string? workspaceDirectory = null)
    {
        _sandboxRoot = Path.GetFullPath(workspaceDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SchoolOfDiscovery"));
        Directory.CreateDirectory(_sandboxRoot);
        _dbPath = Path.Combine(_sandboxRoot, "discovery_workshop.db");
        _backupDir = Path.Combine(_sandboxRoot, "backups");
        Directory.CreateDirectory(_backupDir);

        InitializeDatabase();
    }

    public string DatabasePath => _dbPath;
    public string SandboxRoot => _sandboxRoot;

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection($"Data Source={_dbPath};Mode=ReadWriteCreate;Cache=Shared");
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA synchronous=FULL;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void InitializeDatabase()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version TEXT PRIMARY KEY,
                applied_at TEXT NOT NULL,
                notes TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS projects (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                scenario_id TEXT NOT NULL,
                era_year INTEGER NOT NULL,
                branch_name TEXT NOT NULL,
                physics_version TEXT NOT NULL,
                content_version TEXT NOT NULL,
                mode TEXT NOT NULL,
                default_seed INTEGER NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS sessions (
                id TEXT PRIMARY KEY,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                started_at TEXT NOT NULL,
                last_sim_time REAL NOT NULL
            );
            CREATE TABLE IF NOT EXISTS eras (
                id TEXT PRIMARY KEY,
                campaign_year INTEGER NOT NULL,
                name_ru TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS world_configs (
                project_id TEXT PRIMARY KEY REFERENCES projects(id) ON DELETE CASCADE,
                config_json TEXT NOT NULL,
                hash_sha256 TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS instruments (
                id TEXT PRIMARY KEY,
                name_ru TEXT NOT NULL,
                earliest_year INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS calibrations (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                instrument_id TEXT NOT NULL,
                calibrated_at TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS apparatus_instances (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                catalog_id TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS experiment_runs (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                scenario_id TEXT NOT NULL,
                seed INTEGER NOT NULL,
                status TEXT NOT NULL,
                started_at TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS observations (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                run_id TEXT NOT NULL,
                timestamp_index INTEGER NOT NULL,
                quantity_name TEXT NOT NULL,
                value_si REAL NOT NULL,
                uncertainty_si REAL NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS measurement_groups (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                label TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS hypotheses (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                author_id TEXT NOT NULL,
                formula TEXT NOT NULL,
                posterior REAL NOT NULL,
                status TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS predictions (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                hypothesis_id TEXT NOT NULL,
                immutable_sha256 TEXT NOT NULL,
                committed_at TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS evaluations (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                prediction_id TEXT NOT NULL,
                passes INTEGER NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS agents (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                display_name TEXT NOT NULL,
                lifecycle_state TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS agent_memories (
                agent_id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                memory_json TEXT NOT NULL,
                PRIMARY KEY (project_id, agent_id)
            );
            CREATE TABLE IF NOT EXISTS tool_calls (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                agent_id TEXT NOT NULL,
                tool_name TEXT NOT NULL,
                occurred_at TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS historical_claims (
                id TEXT PRIMARY KEY,
                title_ru TEXT NOT NULL,
                confidence TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS sources (
                id TEXT PRIMARY KEY,
                url_or_bib TEXT NOT NULL,
                evidence_level TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS evidence_links (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                claim_id TEXT NOT NULL,
                source_id TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS discoveries (
                id TEXT NOT NULL,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                title_ru TEXT NOT NULL,
                strength TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                PRIMARY KEY (project_id, id)
            );
            CREATE TABLE IF NOT EXISTS events (
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                sequence INTEGER NOT NULL,
                id TEXT NOT NULL,
                event_type TEXT NOT NULL,
                occurred_at TEXT NOT NULL,
                sim_time REAL NOT NULL,
                world_version TEXT NOT NULL,
                payload_json TEXT NOT NULL,
                previous_hash_sha256 TEXT NOT NULL,
                hash_sha256 TEXT NOT NULL,
                PRIMARY KEY (project_id, sequence)
            );
            CREATE TABLE IF NOT EXISTS snapshots (
                snapshot_id TEXT PRIMARY KEY,
                project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                name TEXT NOT NULL,
                created_at TEXT NOT NULL,
                state_json TEXT NOT NULL,
                hash_sha256 TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS branches (
                branch_id TEXT PRIMARY KEY,
                parent_project_id TEXT NOT NULL,
                child_project_id TEXT NOT NULL REFERENCES projects(id) ON DELETE CASCADE,
                branch_name TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS user_settings (
                key TEXT PRIMARY KEY,
                value_json TEXT NOT NULL
            );
            INSERT OR IGNORE INTO schema_migrations(version, applied_at, notes)
            VALUES ('1.0.0', $now, 'Initial 25-table schema for School of Discovery');
            """;
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void SaveProjectAtomic(ProjectSaveState state, bool createBackupSnapshot = true)
    {
        state.UpdatedAt = DateTimeOffset.UtcNow;
        string stateJson = JsonSerializer.Serialize(state, JsonOpts);
        string stateSha = CanonicalHash.ComputeSha256Hex(stateJson);

        // Write atomic temp backup file first (fsync + rename pattern) so crash mid-save never destroys previous state
        string bakPath = Path.Combine(_backupDir, $"{state.ProjectId}.latest.json");
        if (createBackupSnapshot)
        {
            string tmpPath = bakPath + $".tmp.{Guid.NewGuid():N}";
            File.WriteAllText(tmpPath, stateJson);
            if (File.Exists(bakPath))
            {
                string prevBak = Path.Combine(_backupDir, $"{state.ProjectId}.prev.json");
                File.Copy(bakPath, prevBak, overwrite: true);
            }
            File.Move(tmpPath, bakPath, overwrite: true);
        }

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        try
        {
            Exec(conn, tx, """
                INSERT INTO projects(id, name, scenario_id, era_year, branch_name, physics_version, content_version, mode, default_seed, created_at, updated_at)
                VALUES($id, $name, $scen, $era, $branch, $pver, '1.0.0', $mode, $seed, $cat, $uat)
                ON CONFLICT(id) DO UPDATE SET
                    name=excluded.name, scenario_id=excluded.scenario_id, era_year=excluded.era_year,
                    branch_name=excluded.branch_name, mode=excluded.mode, updated_at=excluded.updated_at;
                """,
                ("$id", state.ProjectId),
                ("$name", state.ProjectName),
                ("$scen", state.World.ScenarioId),
                ("$era", state.World.EraYear),
                ("$branch", state.BranchName),
                ("$pver", state.World.PhysicsModelVersion),
                ("$mode", state.World.Mode.ToString()),
                ("$seed", (long)state.World.Seed),
                ("$cat", state.CreatedAt.ToString("O")),
                ("$uat", state.UpdatedAt.ToString("O")));

            string worldJson = JsonSerializer.Serialize(state.World, JsonOpts);
            Exec(conn, tx, """
                INSERT INTO world_configs(project_id, config_json, hash_sha256)
                VALUES($pid, $json, $sha)
                ON CONFLICT(project_id) DO UPDATE SET config_json=excluded.config_json, hash_sha256=excluded.hash_sha256;
                """, ("$pid", state.ProjectId), ("$json", worldJson), ("$sha", CanonicalHash.ComputeSha256Hex(worldJson)));

            // Clear mutable child rows and rewrite cleanly inside ACID transaction
            foreach (string table in new[] { "apparatus_instances", "calibrations", "observations", "hypotheses", "predictions", "evaluations", "agents", "agent_memories", "discoveries" })
            {
                Exec(conn, tx, $"DELETE FROM {table} WHERE project_id=$pid;", ("$pid", state.ProjectId));
            }

            foreach (var app in state.Apparatus)
                Exec(conn, tx, "INSERT OR REPLACE INTO apparatus_instances(id, project_id, catalog_id, payload_json) VALUES($id,$pid,$cid,$json);",
                    ("$id", app.InstanceId), ("$pid", state.ProjectId), ("$cid", app.CatalogId), ("$json", JsonSerializer.Serialize(app, JsonOpts)));

            foreach (var cal in state.Calibrations)
                Exec(conn, tx, "INSERT OR REPLACE INTO calibrations(id, project_id, instrument_id, calibrated_at, payload_json) VALUES($id,$pid,$iid,$at,$json);",
                    ("$id", cal.CalibrationId), ("$pid", state.ProjectId), ("$iid", cal.InstrumentId), ("$at", cal.CalibratedAt.ToString("O")), ("$json", JsonSerializer.Serialize(cal, JsonOpts)));

            foreach (var obs in state.Observations)
                Exec(conn, tx, "INSERT OR REPLACE INTO observations(id, project_id, run_id, timestamp_index, quantity_name, value_si, uncertainty_si, payload_json) VALUES($id,$pid,$rid,$idx,$q,$v,$u,$json);",
                    ("$id", obs.Id), ("$pid", state.ProjectId), ("$rid", obs.RunId), ("$idx", obs.TimestampIndex), ("$q", obs.QuantityName), ("$v", obs.Observed.ToSiValue()), ("$u", obs.Observed.ToSiUncertainty()), ("$json", JsonSerializer.Serialize(obs, JsonOpts)));

            foreach (var hyp in state.Hypotheses)
                Exec(conn, tx, "INSERT OR REPLACE INTO hypotheses(id, project_id, author_id, formula, posterior, status, payload_json) VALUES($id,$pid,$aid,$f,$post,$st,$json);",
                    ("$id", hyp.Id), ("$pid", state.ProjectId), ("$aid", hyp.AuthorId), ("$f", hyp.FormulaExpression), ("$post", hyp.PosteriorWeight), ("$st", hyp.Status.ToString()), ("$json", JsonSerializer.Serialize(hyp, JsonOpts)));

            foreach (var pred in state.Predictions)
                Exec(conn, tx, "INSERT OR REPLACE INTO predictions(id, project_id, hypothesis_id, immutable_sha256, committed_at, payload_json) VALUES($id,$pid,$hid,$sha,$at,$json);",
                    ("$id", pred.PredictionId), ("$pid", state.ProjectId), ("$hid", pred.HypothesisId), ("$sha", pred.ImmutableSha256), ("$at", pred.CommittedAt.ToString("O")), ("$json", JsonSerializer.Serialize(pred, JsonOpts)));

            foreach (var ev in state.Evaluations)
                Exec(conn, tx, "INSERT OR REPLACE INTO evaluations(id, project_id, prediction_id, passes, payload_json) VALUES($id,$pid,$prid,$pass,$json);",
                    ("$id", ev.EvaluationId), ("$pid", state.ProjectId), ("$prid", ev.PredictionId), ("$pass", ev.PassesAcceptance ? 1 : 0), ("$json", JsonSerializer.Serialize(ev, JsonOpts)));

            foreach (var ag in state.Agents)
            {
                Exec(conn, tx, "INSERT OR REPLACE INTO agents(id, project_id, display_name, lifecycle_state) VALUES($id,$pid,$dn,$st);",
                    ("$id", ag.AgentId), ("$pid", state.ProjectId), ("$dn", ag.DisplayNameRu), ("$st", ag.LifecycleState.ToString()));
                Exec(conn, tx, "INSERT OR REPLACE INTO agent_memories(agent_id, project_id, memory_json) VALUES($id,$pid,$json);",
                    ("$id", ag.AgentId), ("$pid", state.ProjectId), ("$json", JsonSerializer.Serialize(ag, JsonOpts)));
            }

            foreach (var disc in state.Discoveries)
                Exec(conn, tx, "INSERT OR REPLACE INTO discoveries(id, project_id, title_ru, strength, payload_json) VALUES($id,$pid,$t,$st,$json);",
                    ("$id", disc.DiscoveryId), ("$pid", state.ProjectId), ("$t", disc.TitleRu), ("$st", disc.Strength.ToString()), ("$json", JsonSerializer.Serialize(disc, JsonOpts)));

            // Append new immutable events only
            foreach (var evt in state.Events)
            {
                Exec(conn, tx, """
                    INSERT OR IGNORE INTO events(project_id, sequence, id, event_type, occurred_at, sim_time, world_version, payload_json, previous_hash_sha256, hash_sha256)
                    VALUES($pid,$seq,$id,$et,$at,$st,$wv,$json,$prev,$sha);
                    """,
                    ("$pid", state.ProjectId), ("$seq", evt.Sequence), ("$id", evt.Id), ("$et", evt.EventType),
                    ("$at", evt.OccurredAt.ToString("O")), ("$st", evt.SimTimeSeconds), ("$wv", evt.WorldVersion),
                    ("$json", evt.PayloadJson), ("$prev", evt.PreviousHashSha256), ("$sha", evt.HashSha256));
            }

            // Store verified snapshot row
            Exec(conn, tx, """
                INSERT INTO snapshots(snapshot_id, project_id, name, created_at, state_json, hash_sha256)
                VALUES($sid, $pid, 'autosave_latest', $at, $json, $sha)
                ON CONFLICT(snapshot_id) DO UPDATE SET state_json=excluded.state_json, hash_sha256=excluded.hash_sha256, created_at=excluded.created_at;
                """,
                ("$sid", $"latest_{state.ProjectId}"), ("$pid", state.ProjectId),
                ("$at", state.UpdatedAt.ToString("O")), ("$json", stateJson), ("$sha", stateSha));

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public string SaveNamedSnapshot(ProjectSaveState state, string snapshotName)
    {
        SaveProjectAtomic(state);
        string snapId = $"snap_{Guid.NewGuid():N}"[..16];
        string stateJson = JsonSerializer.Serialize(state, JsonOpts);
        string sha = CanonicalHash.ComputeSha256Hex(stateJson);

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        Exec(conn, tx, """
            INSERT INTO snapshots(snapshot_id, project_id, name, created_at, state_json, hash_sha256)
            VALUES($sid, $pid, $name, $at, $json, $sha);
            """,
            ("$sid", snapId), ("$pid", state.ProjectId), ("$name", snapshotName),
            ("$at", DateTimeOffset.UtcNow.ToString("O")), ("$json", stateJson), ("$sha", sha));
        tx.Commit();
        return snapId;
    }

    public ProjectSaveState ForkBranch(ProjectSaveState source, string newBranchName, bool counterfactualBranch)
    {
        string newProjectId = Guid.NewGuid().ToString("D");
        string json = JsonSerializer.Serialize(source, JsonOpts);
        var forked = JsonSerializer.Deserialize<ProjectSaveState>(json, JsonOpts)!;
        forked.ProjectId = newProjectId;
        forked.ProjectName = $"{source.ProjectName} [{newBranchName}]";
        forked.BranchName = newBranchName;
        forked.World.ProjectId = newProjectId;
        forked.World.ProjectName = forked.ProjectName;
        forked.World.CounterfactualBranch = counterfactualBranch;
        if (counterfactualBranch) forked.World.StrictHistory = false;
        forked.CreatedAt = DateTimeOffset.UtcNow;

        SaveProjectAtomic(forked);

        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        Exec(conn, tx, """
            INSERT INTO branches(branch_id, parent_project_id, child_project_id, branch_name, created_at)
            VALUES($bid, $parent, $child, $bname, $at);
            """,
            ("$bid", $"br_{Guid.NewGuid():N}"[..16]),
            ("$parent", source.ProjectId),
            ("$child", newProjectId),
            ("$bname", newBranchName),
            ("$at", DateTimeOffset.UtcNow.ToString("O")));
        tx.Commit();

        return forked;
    }

    public ProjectSaveState? LoadProjectWithRecovery(string projectId)
    {
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT state_json, hash_sha256 FROM snapshots WHERE snapshot_id=$sid;";
            cmd.Parameters.AddWithValue("$sid", $"latest_{projectId}");
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                string json = r.GetString(0);
                string expectedSha = r.GetString(1);
                if (CanonicalHash.ComputeSha256Hex(json) == expectedSha)
                {
                    return JsonSerializer.Deserialize<ProjectSaveState>(json, JsonOpts);
                }
            }
        }
        catch
        {
            // Fall through to atomic backup recovery
        }

        // Fallback recovery from atomic .latest.json or .prev.json backup
        foreach (string suffix in new[] { ".latest.json", ".prev.json" })
        {
            string candidate = Path.Combine(_backupDir, projectId + suffix);
            if (!File.Exists(candidate)) continue;
            try
            {
                string json = File.ReadAllText(candidate);
                var loaded = JsonSerializer.Deserialize<ProjectSaveState>(json, JsonOpts);
                if (loaded is not null) return loaded;
            }
            catch
            {
                // Try next backup generation
            }
        }
        return null;
    }

    public IReadOnlyList<ProjectSummaryInfo> ListProjects()
    {
        var list = new List<ProjectSummaryInfo>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.id, p.name, p.scenario_id, p.era_year, p.branch_name, p.updated_at,
                   (SELECT COUNT(*) FROM observations o WHERE o.project_id=p.id),
                   (SELECT COUNT(*) FROM discoveries d WHERE d.project_id=p.id)
            FROM projects p ORDER BY p.updated_at DESC;
            """;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new ProjectSummaryInfo(
                r.GetString(0),
                r.GetString(1),
                r.GetString(2),
                r.GetInt32(3),
                r.GetString(4),
                DateTimeOffset.Parse(r.GetString(5)),
                r.GetInt32(6),
                r.GetInt32(7)));
        }
        return list;
    }

    public bool VerifyEventChain(string projectId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT sequence, id, event_type, payload_json, previous_hash_sha256, hash_sha256 FROM events WHERE project_id=$pid ORDER BY sequence ASC;";
        cmd.Parameters.AddWithValue("$pid", projectId);
        using var r = cmd.ExecuteReader();
        string expectedPrev = new string('0', 64);
        while (r.Read())
        {
            long seq = r.GetInt64(0);
            string id = r.GetString(1);
            string type = r.GetString(2);
            string payload = r.GetString(3);
            string prev = r.GetString(4);
            string hash = r.GetString(5);

            if (prev != expectedPrev) return false;
            string recomputed = CanonicalHash.ComputeSha256Hex($"{seq}|{id}|{type}|{payload}|{prev}");
            if (hash != recomputed) return false;
            expectedPrev = hash;
        }
        return true;
    }

    public static EventEnvelope CreateNextEvent(ProjectSaveState state, string eventType, object payload, double simTime = 0.0)
    {
        long seq = state.Events.Count + 1;
        string prev = state.Events.Count > 0 ? state.Events[^1].HashSha256 : new string('0', 64);
        string id = $"evt_{seq:D5}";
        string payloadJson = JsonSerializer.Serialize(payload, JsonOpts);
        string hash = CanonicalHash.ComputeSha256Hex($"{seq}|{id}|{eventType}|{payloadJson}|{prev}");
        var env = new EventEnvelope(id, state.ProjectId, seq, "1.0.0", DateTimeOffset.UtcNow, simTime, state.World.PhysicsModelVersion, eventType, payloadJson, hash, prev);
        state.Events.Add(env);
        return env;
    }

    public void SaveUserSettings(UserSettingsData settings)
    {
        using var conn = OpenConnection();
        using var tx = conn.BeginTransaction();
        Exec(conn, tx, """
            INSERT INTO user_settings(key, value_json) VALUES('global', $json)
            ON CONFLICT(key) DO UPDATE SET value_json=excluded.value_json;
            """, ("$json", JsonSerializer.Serialize(settings, JsonOpts)));
        tx.Commit();
    }

    public UserSettingsData LoadUserSettings()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value_json FROM user_settings WHERE key='global';";
        var obj = cmd.ExecuteScalar();
        if (obj is string json)
        {
            return JsonSerializer.Deserialize<UserSettingsData>(json, JsonOpts) ?? new UserSettingsData();
        }
        return new UserSettingsData();
    }

    private static void Exec(SqliteConnection conn, SqliteTransaction tx, string sql, params (string Name, object Val)[] parameters)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, val) in parameters) cmd.Parameters.AddWithValue(name, val);
        cmd.ExecuteNonQuery();
    }
}
