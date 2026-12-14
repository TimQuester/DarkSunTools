using DarkSunRE.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DarkSunRE.Services
{
    /// <summary>
    /// Builds a searchable index over the translation JSON files in a project:
    /// GPL strings, text resources, DATA/OJFF names and interface fields.
    /// </summary>
    public static class JsonStringSearchService
    {
        private static readonly (string Original, string Translation)[] Pairs =
        {
            ("OriginalString", "NewString"),
            ("OriginalText", "TranslatedText"),
            ("OriginalText", "Text"),
            ("OriginalName", "Name"),
            ("OriginalShortName", "ShortName"),
            ("OriginalValue", "Value")
        };

        private static readonly HashSet<string> PairedFields = new()
        {
            "OriginalString", "NewString",
            "OriginalText", "TranslatedText", "Text",
            "OriginalName", "Name",
            "OriginalShortName", "ShortName",
            "OriginalValue", "Value"
        };

        public static List<JsonSearchResult> IndexFolder(
            string jsonFolder,
            Action<string>? onError = null)
        {
            var results = new List<JsonSearchResult>();
            if (string.IsNullOrWhiteSpace(jsonFolder) || !Directory.Exists(jsonFolder))
                return results;

            foreach (string file in Directory.GetFiles(jsonFolder, "*.json", SearchOption.TopDirectoryOnly)
                         .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
                    Walk(document.RootElement, string.Empty, string.Empty,
                        Path.GetFileName(file), results);
                }
                catch (Exception ex)
                {
                    onError?.Invoke($"{Path.GetFileName(file)}: {ex.Message}");
                }
            }

            return results;
        }

        private static void Walk(
            JsonElement element,
            string path,
            string parentContext,
            string fileName,
            List<JsonSearchResult> results)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Walk(item, $"{path}[{index}]", parentContext, fileName, results);
                    index++;
                }
                return;
            }

            if (element.ValueKind != JsonValueKind.Object)
                return;

            var properties = element.EnumerateObject().ToList();
            var byName = properties.ToDictionary(
                property => property.Name,
                property => property.Value,
                StringComparer.Ordinal);

            string context = BuildContext(properties, byName, parentContext);

            foreach ((string originalField, string translationField) in Pairs)
            {
                bool hasOriginal = byName.TryGetValue(originalField, out JsonElement originalElement);
                bool hasTranslation = byName.TryGetValue(translationField, out JsonElement translationElement);
                if (!hasOriginal && !hasTranslation)
                    continue;

                string original = hasOriginal && originalElement.ValueKind == JsonValueKind.String
                    ? originalElement.GetString() ?? string.Empty
                    : string.Empty;
                string translation = hasTranslation && translationElement.ValueKind == JsonValueKind.String
                    ? translationElement.GetString() ?? string.Empty
                    : string.Empty;

                results.Add(new JsonSearchResult
                {
                    FileName = fileName,
                    Context = originalField == "OriginalShortName"
                        ? $"{context} (short)"
                        : context,
                    JsonPath = path,
                    Original = original,
                    Translation = translation
                });
            }

            foreach (JsonProperty property in properties)
            {
                if (PairedFields.Contains(property.Name))
                    continue;
                Walk(
                    property.Value,
                    string.IsNullOrEmpty(path) ? property.Name : $"{path}.{property.Name}",
                    context,
                    fileName,
                    results);
            }
        }

        private static string BuildContext(
            List<JsonProperty> properties,
            Dictionary<string, JsonElement> byName,
            string parentContext)
        {
            string GetString(string name) =>
                byName.TryGetValue(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString() ?? string.Empty
                    : string.Empty;

            bool Has(string name) => byName.ContainsKey(name);

            if (Has("ResourceName") && !Has("StringNumber"))
                return GetString("ResourceName");
            if (Has("StringNumber"))
                return string.IsNullOrEmpty(parentContext)
                    ? $"#{byName["StringNumber"]}"
                    : $"{parentContext} #{byName["StringNumber"]}";

            if (Has("ContainerName") && Has("ResourceId"))
                return $"{GetString("ContainerName")} {GetString("ResourceId")}";

            if (Has("Name") && Has("OriginalValue") && !Has("OriginalName"))
                return string.IsNullOrEmpty(parentContext)
                    ? GetString("Name")
                    : $"{parentContext} / {GetString("Name")}";

            if (Has("Tag") && Has("Number"))
                return $"{GetString("Tag")}-{byName["Number"]}";

            if (Has("Kind") && Has("Number"))
                return $"{GetString("Kind")} #{byName["Number"]}";

            return parentContext;
        }
    }
}
