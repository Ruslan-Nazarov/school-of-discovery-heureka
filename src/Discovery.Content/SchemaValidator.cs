using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Discovery.Domain;

namespace Discovery.Content;

/// <summary>
/// Strict JSON schema and security validator matching schemas/*.schema.json
/// (max payload size, max depth, identifier regex, no path traversal / zip bombs).
/// </summary>
public static partial class SchemaValidator
{
    public const int MaxJsonBytes = 2 * 1024 * 1024; // 2 MB
    public const int MaxJsonDepth = 32;

    [GeneratedRegex(@"^[a-zA-Z0-9_.:-]+$", RegexOptions.Compiled)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$", RegexOptions.Compiled)]
    private static partial Regex SemVerPattern();

    [GeneratedRegex(@"^[0-9a-f]{64}$", RegexOptions.Compiled)]
    private static partial Regex Sha256Pattern();

    public static JsonDocument ParseAndGuard(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new SchemaValidationException("Пустой JSON-документ.");
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxJsonBytes)
            throw new SchemaValidationException($"Превышен максимальный размер JSON ({MaxJsonBytes} байт).");

        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxJsonDepth });
        }
        catch (JsonException ex)
        {
            throw new SchemaValidationException($"Невалидный JSON или превышена глубина вложенности: {ex.Message}");
        }
    }

    public static void ValidateScenarioJson(string json)
    {
        using var doc = ParseAndGuard(json);
        var root = doc.RootElement;
        EnsureObject(root, "scenario");
        RequireSemVer(root, "schema_version");
        RequireId(root, "id");
        RequireString(root, "title_ru", 3);
        RequireIntRange(root, "era_year", 1400, 2100);
        RequireBool(root, "strict_history");
        RequireId(root, "scientific_model_id");
        RequireString(root, "question_ru", 10);
        RequireArray(root, "apparatus_catalog_ids", 1);
        RequireArray(root, "controllable_variables", 1);
        RequireArray(root, "measurable_variables", 1);
        RequireProperty(root, "source_refs");
        RequireArray(root, "assumptions", 1);
        RequireProperty(root, "validation");
    }

    public static void ValidateAgentActionJson(string json)
    {
        using var doc = ParseAndGuard(json);
        var root = doc.RootElement;
        EnsureObject(root, "agent-action");
        RequireSemVer(root, "schema_version");
        RequireId(root, "action_id");
        RequireId(root, "agent_id");
        string kind = RequireString(root, "kind", 3);
        string[] allowedKinds =
        [
            "inspect_instruments", "inspect_data", "propose_hypothesis",
            "commit_prediction", "plan_experiment", "request_experiment",
            "summarize_evidence", "write_notebook", "stop_and_report"
        ];
        if (!allowedKinds.Contains(kind, StringComparer.Ordinal))
            throw new SchemaValidationException($"Запрещённое действие агента '{kind}' (не входит в allowlist).");
        RequireProperty(root, "arguments");
        RequireString(root, "reason_short", 5);
        RequireArray(root, "causal_data_ids", 0);
    }

    public static void ValidateWorldArchiveJson(string json)
    {
        using var doc = ParseAndGuard(json);
        var root = doc.RootElement;
        EnsureObject(root, "world-archive");
        RequireSemVer(root, "schema_version");
        RequireId(root, "world_id");
        RequireSemVer(root, "model_version");
        string prng = RequireString(root, "prng", 3);
        if (prng != "pcg32-v1")
            throw new SchemaValidationException($"Неподдерживаемый PRNG '{prng}', ожидается 'pcg32-v1'.");
        if (!root.TryGetProperty("seed", out var seedEl) || seedEl.ValueKind != JsonValueKind.Number || seedEl.GetInt64() < 0)
            throw new SchemaValidationException("Поле 'seed' должно быть целым >= 0.");
        RequireArray(root, "events", 0);
        RequireArray(root, "snapshots", 0);
        RequireSha256(root, "content_manifest_sha256");

        // Ensure snapshot blob_path entries cannot escape sandbox
        foreach (var snap in root.GetProperty("snapshots").EnumerateArray())
        {
            if (snap.TryGetProperty("blob_path", out var bp) && bp.ValueKind == JsonValueKind.String)
                ValidateRelativeSandboxPath(bp.GetString() ?? "");
        }
    }

    public static void ValidateEvidenceJson(string json)
    {
        using var doc = ParseAndGuard(json);
        var root = doc.RootElement;
        EnsureObject(root, "evidence");
        RequireSemVer(root, "schema_version");
        RequireId(root, "id");
        string kind = RequireString(root, "kind", 3);
        string[] allowed = ["historical_fact", "simulated_measurement", "model_prediction", "algorithmic_hypothesis", "LLM_opinion", "user_hypothesis", "discovery_claim"];
        if (!allowed.Contains(kind, StringComparer.Ordinal))
            throw new SchemaValidationException($"Недопустимый kind '{kind}' в evidence.");
        RequireString(root, "claim", 8);
        RequireId(root, "author_id");
        RequireArray(root, "supporting_ids", 0);
        RequireArray(root, "limitations", 0);
        RequireString(root, "created_at", 8);
        string conf = RequireString(root, "confidence_type", 3);
        string[] confs = ["unknown", "tentative", "supported", "strong_in_model", "inconclusive"];
        if (!confs.Contains(conf, StringComparer.Ordinal))
            throw new SchemaValidationException($"Недопустимый confidence_type '{conf}'.");
    }

    public static string ValidateRelativeSandboxPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            throw new SchemaValidationException("Пустой относительный путь.");
        if (Path.IsPathRooted(relativePath) || relativePath.Contains("..", StringComparison.Ordinal) || relativePath.Contains(':'))
            throw new SchemaValidationException($"Обнаружена попытка выхода за границы песочницы (path traversal): '{relativePath}'.");
        return relativePath.Replace('\\', '/');
    }

    public static string ResolveSafePathUnderRoot(string sandboxRoot, string untrustedRelativePath)
    {
        ValidateRelativeSandboxPath(untrustedRelativePath);
        string fullRoot = Path.GetFullPath(sandboxRoot);
        string fullTarget = Path.GetFullPath(Path.Combine(fullRoot, untrustedRelativePath));
        if (!fullTarget.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            throw new SchemaValidationException($"Путь '{untrustedRelativePath}' выходит за пределы каталога проекта.");
        return fullTarget;
    }

    private static void EnsureObject(JsonElement el, string name)
    {
        if (el.ValueKind != JsonValueKind.Object)
            throw new SchemaValidationException($"Корневой элемент '{name}' должен быть JSON-объектом.");
    }

    private static JsonElement RequireProperty(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el))
            throw new SchemaValidationException($"Отсутствует обязательное поле '{prop}'.");
        return el;
    }

    private static string RequireString(JsonElement obj, string prop, int minLen)
    {
        var el = RequireProperty(obj, prop);
        if (el.ValueKind != JsonValueKind.String)
            throw new SchemaValidationException($"Поле '{prop}' должно быть строкой.");
        string s = el.GetString() ?? "";
        if (s.Length < minLen)
            throw new SchemaValidationException($"Поле '{prop}' короче {minLen} символов.");
        return s;
    }

    private static void RequireId(JsonElement obj, string prop)
    {
        string s = RequireString(obj, prop, 3);
        if (s.Length > 128 || !IdPattern().IsMatch(s))
            throw new SchemaValidationException($"Идентификатор '{prop}' = '{s}' не соответствует шаблону.");
    }

    private static void RequireSemVer(JsonElement obj, string prop)
    {
        string s = RequireString(obj, prop, 5);
        if (!SemVerPattern().IsMatch(s))
            throw new SchemaValidationException($"Версия '{prop}' = '{s}' должна соответствовать X.Y.Z.");
    }

    private static void RequireSha256(JsonElement obj, string prop)
    {
        string s = RequireString(obj, prop, 64);
        if (!Sha256Pattern().IsMatch(s))
            throw new SchemaValidationException($"Поле '{prop}' должно быть 64-символьным hex SHA-256.");
    }

    private static void RequireIntRange(JsonElement obj, string prop, int min, int max)
    {
        var el = RequireProperty(obj, prop);
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out int v) || v < min || v > max)
            throw new SchemaValidationException($"Поле '{prop}' должно быть целым в диапазоне [{min}..{max}].");
    }

    private static void RequireBool(JsonElement obj, string prop)
    {
        var el = RequireProperty(obj, prop);
        if (el.ValueKind != JsonValueKind.True && el.ValueKind != JsonValueKind.False)
            throw new SchemaValidationException($"Поле '{prop}' должно быть boolean.");
    }

    private static void RequireArray(JsonElement obj, string prop, int minItems)
    {
        var el = RequireProperty(obj, prop);
        if (el.ValueKind != JsonValueKind.Array || el.GetArrayLength() < minItems)
            throw new SchemaValidationException($"Поле '{prop}' должно быть массивом (minItems={minItems}).");
    }
}
