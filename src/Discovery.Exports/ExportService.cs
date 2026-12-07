using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using Discovery.Content;
using Discovery.Domain;
using Discovery.Domain.Models;
using Discovery.Domain.Security;
using Discovery.Persistence;

namespace Discovery.Exports;

public sealed record ExportResult(
    string OutputDirectory,
    string ArchiveZipPath,
    string HtmlReportPath,
    string CsvPath,
    string WorldArchiveJsonPath,
    string ManifestSha256);

/// <summary>
/// Exports safe CSV, Markdown, JS-free HTML reports, and schema-validated World Archive ZIPs.
/// Enforces zip-bomb and path-traversal guards on import (DATA-03, DATA-06, DATA-08).
/// </summary>
public static class ExportService
{
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };

    public static ExportResult ExportProjectBundle(
        ProjectSaveState state,
        ExperimentScenarioSpec scenario,
        string destinationDirectory)
    {
        string outDir = Path.GetFullPath(destinationDirectory);
        Directory.CreateDirectory(outDir);

        string csv = BuildObservationsCsv(state.Observations);
        string csvPath = Path.Combine(outDir, "observations.csv");
        File.WriteAllText(csvPath, csv, Encoding.UTF8);

        string experimentJson = BuildExperimentJson(state, scenario);
        string experimentPath = Path.Combine(outDir, "experiment.json");
        File.WriteAllText(experimentPath, experimentJson, Encoding.UTF8);

        string provenanceJson = JsonSerializer.Serialize(new
        {
            schema_version = "1.0.0",
            project_id = state.ProjectId,
            counterfactual_branch = state.World.CounterfactualBranch,
            calibrations = state.Calibrations,
            discoveries = state.Discoveries,
            hints = state.HintHistory,
            historical_sources = scenario.HistoricalSourceIds
        }, PrettyJson);
        string provPath = Path.Combine(outDir, "provenance.json");
        File.WriteAllText(provPath, provenanceJson, Encoding.UTF8);

        string html = BuildSafeHtmlNotebookReport(state, scenario);
        string htmlPath = Path.Combine(outDir, "report.html");
        File.WriteAllText(htmlPath, html, Encoding.UTF8);

        string md = BuildMarkdownReport(state, scenario);
        string mdPath = Path.Combine(outDir, "report.md");
        File.WriteAllText(mdPath, md, Encoding.UTF8);

        string worldArchiveJson = BuildWorldArchiveJson(state, csv, experimentJson, provenanceJson);
        SchemaValidator.ValidateWorldArchiveJson(worldArchiveJson);
        string worldArchivePath = Path.Combine(outDir, "world_archive.json");
        File.WriteAllText(worldArchivePath, worldArchiveJson, Encoding.UTF8);

        var manifestObj = new
        {
            schema_version = "1.0.0",
            project_id = state.ProjectId,
            project_name = state.ProjectName,
            exported_at = DateTimeOffset.UtcNow,
            counterfactual_warning = state.World.CounterfactualBranch
                ? "ВНИМАНИЕ: события этой ветви моделирования не являются историческими фактами."
                : null,
            files = new Dictionary<string, string>
            {
                ["observations.csv"] = CanonicalHash.ComputeSha256Hex(csv),
                ["experiment.json"] = CanonicalHash.ComputeSha256Hex(experimentJson),
                ["provenance.json"] = CanonicalHash.ComputeSha256Hex(provenanceJson),
                ["world_archive.json"] = CanonicalHash.ComputeSha256Hex(worldArchiveJson),
                ["report.html"] = CanonicalHash.ComputeSha256Hex(html),
                ["report.md"] = CanonicalHash.ComputeSha256Hex(md)
            }
        };
        string manifestJson = JsonSerializer.Serialize(manifestObj, PrettyJson);
        File.WriteAllText(Path.Combine(outDir, "manifest.json"), manifestJson, Encoding.UTF8);

        string readme = $"""
            Школа открытий — Научный архив эксперимента
            Проект: {state.ProjectName} ({state.ProjectId})
            Сценарий: {scenario.Code} — {scenario.TitleRu} ({scenario.EraYear} г.)
            Ветвь: {state.BranchName} (контрфактическая: {state.World.CounterfactualBranch})
            Сид / PRNG: {state.World.Seed} / {state.World.PrngAlgorithm}
            Секреты и API-ключи в экспорт НЕ включаются.
            """;
        File.WriteAllText(Path.Combine(outDir, "README.txt"), readme, Encoding.UTF8);

        string zipPath = Path.Combine(outDir, $"archive_{state.ProjectId[..8]}.zip");
        if (File.Exists(zipPath)) File.Delete(zipPath);
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (string file in new[] { "manifest.json", "experiment.json", "observations.csv", "provenance.json", "world_archive.json", "report.html", "report.md", "README.txt" })
            {
                zip.CreateEntryFromFile(Path.Combine(outDir, file), file);
            }
        }

        return new ExportResult(outDir, zipPath, htmlPath, csvPath, worldArchivePath, CanonicalHash.ComputeSha256Hex(manifestJson));
    }

    public static ProjectSaveState ImportWorldArchiveJson(string worldArchiveJson, ProjectSaveState baseTemplate)
    {
        SchemaValidator.ValidateWorldArchiveJson(worldArchiveJson);
        using var doc = SchemaValidator.ParseAndGuard(worldArchiveJson);
        var root = doc.RootElement;
        string worldId = root.GetProperty("world_id").GetString()!;
        ulong seed = root.GetProperty("seed").GetUInt64();
        bool branch = root.TryGetProperty("history_branch", out var hb) && hb.GetBoolean();

        baseTemplate.World.WorldId = worldId;
        baseTemplate.World.Seed = seed;
        baseTemplate.World.CounterfactualBranch = branch;
        return baseTemplate;
    }

    public static Dictionary<string, string> SafeReadArchiveZip(string zipPath, string sandboxRoot)
    {
        const int MaxEntries = 200;
        const long MaxTotalBytes = 16 * 1024 * 1024;
        long totalUncompressed = 0;
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);

        using var zip = ZipFile.OpenRead(zipPath);
        if (zip.Entries.Count > MaxEntries)
            throw new SchemaValidationException($"Архив содержит слишком много файлов ({zip.Entries.Count} > {MaxEntries}).");

        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            _ = SchemaValidator.ResolveSafePathUnderRoot(sandboxRoot, entry.FullName);

            if (entry.Length > MaxTotalBytes || totalUncompressed + entry.Length > MaxTotalBytes)
                throw new SchemaValidationException("Обнаружена возможная zip-бомба: превышен лимит распакованного размера.");

            using var stream = entry.Open();
            using var ms = new MemoryStream();
            byte[] buf = new byte[8192];
            int read;
            while ((read = stream.Read(buf, 0, buf.Length)) > 0)
            {
                totalUncompressed += read;
                if (totalUncompressed > MaxTotalBytes)
                    throw new SchemaValidationException("Обнаружена zip-бомба при потоковом чтении.");
                ms.Write(buf, 0, read);
            }
            entries[entry.FullName.Replace('\\', '/')] = Encoding.UTF8.GetString(ms.ToArray());
        }
        return entries;
    }

    public static string BuildObservationsCsv(IReadOnlyList<ObservationRecord> observations)
    {
        var sb = new StringBuilder();
        sb.AppendLine("id,run_id,timestamp_index,quantity,value_si,unit,standard_uncertainty,instrument_id,calibration_id,is_held_out,provenance_id");
        foreach (var o in observations)
        {
            sb.AppendLine(string.Join(",",
                EscapeCsv(o.Id),
                EscapeCsv(o.RunId),
                o.TimestampIndex.ToString(CultureInfo.InvariantCulture),
                EscapeCsv(o.QuantityName),
                o.Observed.ToSiValue().ToString("G10", CultureInfo.InvariantCulture),
                EscapeCsv(o.Observed.Unit),
                o.Observed.ToSiUncertainty().ToString("G6", CultureInfo.InvariantCulture),
                EscapeCsv(o.InstrumentId),
                EscapeCsv(o.CalibrationId),
                o.IsHeldOut ? "true" : "false",
                EscapeCsv(o.ProvenanceId)));
        }
        return sb.ToString();
    }

    private static string BuildExperimentJson(ProjectSaveState state, ExperimentScenarioSpec scenario)
    {
        var firstObs = state.Observations.FirstOrDefault();
        var obsList = state.Observations.Select(o => new
        {
            id = o.Id,
            timestamp_index = o.TimestampIndex,
            quantity = o.QuantityName,
            instrument_id = o.InstrumentId,
            observed = new
            {
                value = o.Observed.Value,
                unit = o.Observed.Unit,
                standard_uncertainty = o.Observed.StandardUncertainty,
                method = o.Observed.Method
            },
            provenance_id = o.ProvenanceId
        }).ToArray();

        return JsonSerializer.Serialize(new
        {
            schema_version = "1.0.0",
            id = $"exp_{state.ProjectId[..8]}",
            scenario_id = scenario.Id,
            physics_model_version = state.World.PhysicsModelVersion,
            seed = state.World.Seed,
            config = new Dictionary<string, object>(),
            instrument = new
            {
                id = firstObs?.InstrumentId ?? scenario.RecommendedInstruments.FirstOrDefault() ?? "clock_17c_reconstruction_01",
                calibration_id = firstObs?.CalibrationId ?? "uncalibrated",
                sigma_random = new { value = firstObs?.Observed.StandardUncertainty ?? 0.01, unit = firstObs?.Observed.Unit ?? "s" },
                bias_model = "additive"
            },
            observations = obsList,
            status = "completed"
        }, PrettyJson);
    }

    private static string BuildWorldArchiveJson(ProjectSaveState state, string csv, string expJson, string provJson)
    {
        string manifestSha = CanonicalHash.ComputeSha256Hex(csv + expJson + provJson);
        var events = state.Events.Select(e => new
        {
            id = e.Id,
            sequence = e.Sequence,
            event_type = e.EventType,
            payload = new { data = e.PayloadJson },
            hash_sha256 = e.HashSha256
        }).ToArray();

        return JsonSerializer.Serialize(new
        {
            schema_version = "1.0.0",
            world_id = state.World.WorldId,
            model_version = state.World.PhysicsModelVersion,
            prng = "pcg32-v1",
            seed = state.World.Seed,
            events,
            snapshots = new[]
            {
                new
                {
                    sequence = 1,
                    blob_path = $"snapshots/state-{state.ProjectId[..8]}.json",
                    hash_sha256 = CanonicalHash.ComputeSha256Hex(expJson)
                }
            },
            content_manifest_sha256 = manifestSha,
            history_branch = state.World.CounterfactualBranch,
            created_at = state.CreatedAt.ToString("O")
        }, PrettyJson);
    }

    public static string BuildSafeHtmlNotebookReport(ProjectSaveState state, ExperimentScenarioSpec scenario)
    {
        // Zero JavaScript, strict HTML encoding of all dynamic fields
        string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"ru\"><head><meta charset=\"utf-8\">");
        sb.AppendLine($"<title>Отчёт исследования — {E(state.ProjectName)}</title>");
        sb.AppendLine("<style>body{font-family:Segoe UI,Arial,sans-serif;background:#F2EDE3;color:#22282D;margin:32px;line-height:1.5;}h1,h2{color:#22282D;border-bottom:2px solid #EF8B2C;padding-bottom:4px;}.badge{display:inline-block;padding:4px 10px;border-radius:4px;background:#4B84A5;color:#fff;font-size:12px;}.warn{background:#EF8B2C;color:#22282D;padding:10px;border-radius:6px;font-weight:bold;}table{border-collapse:collapse;width:100%;margin:16px 0;}th,td{border:1px solid #B8B0A2;padding:6px 10px;text-align:left;}th{background:#22282D;color:#F2EDE3;}</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>Школа открытий: {E(scenario.TitleRu)} ({E(scenario.Code)})</h1>");
        sb.AppendLine($"<p><span class=\"badge\">Эпоха: {scenario.EraYear} г.</span> <span class=\"badge\">Сид: {state.World.Seed}</span> <span class=\"badge\">Ветвь: {E(state.BranchName)}</span></p>");

        if (state.World.CounterfactualBranch)
        {
            sb.AppendLine("<div class=\"warn\">ПРЕДУПРЕЖДЕНИЕ: События данной альтернативной ветви симуляции не являются историческими фактами.</div>");
        }

        sb.AppendLine($"<h2>Вопрос исследования</h2><p>{E(scenario.QuestionRu)}</p>");
        sb.AppendLine("<h2>Ограничения модели и допущения</h2><ul>");
        foreach (string a in scenario.Assumptions.Concat(scenario.ModelLimits))
            sb.AppendLine($"<li>{E(a)}</li>");
        sb.AppendLine("</ul>");

        sb.AppendLine("<h2>Зафиксированные гипотезы</h2><table><tr><th>Автор</th><th>Формула</th><th>Вес (Posterior)</th><th>Статус</th></tr>");
        foreach (var h in state.Hypotheses)
            sb.AppendLine($"<tr><td>{E(h.AuthorId)} ({E(h.AuthorKind.ToString())})</td><td><code>{E(h.FormulaExpression)}</code></td><td>{h.PosteriorWeight:F3}</td><td>{E(h.Status.ToString())}</td></tr>");
        sb.AppendLine("</table>");

        sb.AppendLine($"<h2>Таблица измерений (всего: {state.Observations.Count})</h2><table><tr><th>ID</th><th>Величина</th><th>Значение (SI)</th><th>Неопределённость</th><th>Прибор</th><th>Отложенный тест</th></tr>");
        foreach (var o in state.Observations.Take(200))
            sb.AppendLine($"<tr><td>{E(o.Id)}</td><td>{E(o.QuantityName)}</td><td>{o.Observed.ToSiValue():G6} {E(o.Observed.Unit)}</td><td>±{o.Observed.ToSiUncertainty():G3}</td><td>{E(o.InstrumentId)}</td><td>{(o.IsHeldOut ? "Да" : "Нет")}</td></tr>");
        sb.AppendLine("</table>");

        if (state.Discoveries.Count > 0)
        {
            sb.AppendLine("<h2>Публикации открытий</h2>");
            foreach (var d in state.Discoveries)
                sb.AppendLine($"<p><b>{E(d.TitleRu)}</b> [{E(d.Strength.ToString())}, {E(d.Authorship.ToString())}]: {E(d.ClaimTextRu)}<br/>SHA-256 прогноза: <code>{E(d.PrecommittedPredictionSha256)}</code></p>");
        }

        sb.AppendLine("</body></html>");
        return sb.ToString();
    }

    public static string BuildMarkdownReport(ProjectSaveState state, ExperimentScenarioSpec scenario)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Отчёт: {scenario.Code} — {scenario.TitleRu}");
        sb.AppendLine($"- **Эпоха**: {scenario.EraYear} | **Строгая история**: {state.World.StrictHistory} | **Контрфактическая ветвь**: {state.World.CounterfactualBranch}");
        sb.AppendLine($"- **Сид**: {state.World.Seed} | **Версия физики**: {state.World.PhysicsModelVersion}");
        if (state.World.CounterfactualBranch)
            sb.AppendLine("> **ВНИМАНИЕ:** события этой ветви не являются историческими фактами.");
        sb.AppendLine($"\n## Гипотезы ({state.Hypotheses.Count})");
        foreach (var h in state.Hypotheses)
            sb.AppendLine($"- `{h.FormulaExpression}` (Posterior: {h.PosteriorWeight:F3}, Статус: {h.Status})");
        sb.AppendLine($"\n## Наблюдения ({state.Observations.Count})");
        foreach (var o in state.Observations.Take(20))
            sb.AppendLine($"- `{o.Id}`: {o.QuantityName} = {o.Observed.ToSiValue():G6} ± {o.Observed.ToSiUncertainty():G3} {o.Observed.Unit} ({o.InstrumentId})");
        return sb.ToString();
    }

    private static string EscapeCsv(string s) =>
        s.Contains(',') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
}
