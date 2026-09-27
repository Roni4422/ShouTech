using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShouTech.App.Localization
{
    public static class ErrorCatalog
    {
        private sealed class RawEntry
        {
            [JsonPropertyName("type")]
            public string Type { get; set; } = "System";

            [JsonPropertyName("name")]
            public string Name { get; set; } = "Unknown";

            [JsonPropertyName("message")]
            public string Message { get; set; } = string.Empty;
        }

        private static readonly Lazy<IReadOnlyDictionary<string, RawEntry>> Catalog = new(Load);

        public static string Get(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return "Unknown application error.";

            return Catalog.Value.TryGetValue(code, out var entry)
                ? entry.Message
                : code;
        }

        public static ErrorDefinition Resolve(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return new ErrorDefinition(
                    "ERROR",
                    "UnknownError",
                    "Unknown application error.",
                    false);
            }

            var normalizedCode = code.Trim();

            if (Catalog.Value.TryGetValue(normalizedCode, out var entry))
            {
                return new ErrorDefinition(
                    normalizedCode,
                    entry.Name,
                    entry.Message,
                    string.Equals(entry.Type, "User", StringComparison.OrdinalIgnoreCase));
            }

            // Code not registered in Errors.json yet - fall back gracefully instead of
            // throwing, and infer System/User only from a conventional prefix.
            var isUserError =
                normalizedCode.StartsWith("USR_", StringComparison.OrdinalIgnoreCase) ||
                normalizedCode.StartsWith("USR-", StringComparison.OrdinalIgnoreCase) ||
                normalizedCode.StartsWith("USER_", StringComparison.OrdinalIgnoreCase) ||
                normalizedCode.StartsWith("USER-", StringComparison.OrdinalIgnoreCase);

            return new ErrorDefinition(
                normalizedCode,
                "UnregisteredError",
                $"لم يتم تسجيل هذا الخطأ ({normalizedCode}) بالكتالوج بعد.",
                isUserError);
        }

        private static Dictionary<string, RawEntry> Load()
        {
            try
            {
                var path = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "Resources",
                    "Errors",
                    "Errors.json");

                if (!File.Exists(path))
                    return new Dictionary<string, RawEntry>(StringComparer.OrdinalIgnoreCase);

                var json = File.ReadAllText(path);

                return JsonSerializer.Deserialize<Dictionary<string, RawEntry>>(json)
                    ?? new Dictionary<string, RawEntry>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                return new Dictionary<string, RawEntry>(StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    public sealed class ErrorDefinition
    {
        public string Code { get; }
        public string Name { get; }
        public string Message { get; }
        public bool IsUserError { get; }

        public ErrorDefinition(
            string code,
            string name,
            string message,
            bool isUserError)
        {
            Code = code;
            Name = name;
            Message = message;
            IsUserError = isUserError;
        }
    }
}

