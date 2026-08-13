using System.Drawing;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VrcRecentOcrChecker;

internal sealed class ToolSettingsStore
{
    private readonly string _path;

    public ToolSettingsStore(string path)
    {
        _path = path;
    }

    public ToolSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new ToolSettings();
        }

        try
        {
            var text = File.ReadAllText(_path);
            var node = JsonNode.Parse(text);
            if (node is not JsonObject obj)
            {
                return new ToolSettings();
            }

            return new ToolSettings
            {
                SettingsVersion = ReadInt(obj, "SettingsVersion", 1),
                RecentOcrRectangle = ReadRectangle(obj["RecentOcrRectangle"]),
                IgnoredUserIds = ReadStringList(obj["IgnoredUserIds"]),
                IgnoredDisplayNames = ReadStringList(obj["IgnoredDisplayNames"]),
                EnableLoosePostOcrMatching = ReadBool(obj, "EnableLoosePostOcrMatching", false)
            };
        }
        catch
        {
            return new ToolSettings();
        }
    }

    public void Save(ToolSettings settings)
    {
        var obj = new JsonObject
        {
            ["SettingsVersion"] = settings.SettingsVersion
        };

        if (settings.RecentOcrRectangle is { } rect)
        {
            obj["RecentOcrRectangle"] = new JsonObject
            {
                ["X"] = rect.X,
                ["Y"] = rect.Y,
                ["Width"] = rect.Width,
                ["Height"] = rect.Height
            };
        }
        else
        {
            obj["RecentOcrRectangle"] = null;
        }

        obj["IgnoredUserIds"] = new JsonArray(settings.IgnoredUserIds.Select(v => JsonValue.Create(v)).ToArray<JsonNode?>());
        obj["IgnoredDisplayNames"] = new JsonArray(settings.IgnoredDisplayNames.Select(v => JsonValue.Create(v)).ToArray<JsonNode?>());
        obj["EnableLoosePostOcrMatching"] = settings.EnableLoosePostOcrMatching;

        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllText(_path, obj.ToJsonString(JsonOptions.Indented));
    }

    public void SaveRectangleOnly(Rectangle rectangle)
    {
        var settings = Load();
        settings.RecentOcrRectangle = rectangle;
        Save(settings);
    }

    private static int ReadInt(JsonObject obj, string name, int fallback)
    {
        return obj[name]?.GetValue<int?>() ?? fallback;
    }

    private static bool ReadBool(JsonObject obj, string name, bool fallback)
    {
        return obj[name]?.GetValue<bool?>() ?? fallback;
    }

    private static List<string> ReadStringList(JsonNode? node)
    {
        if (node is not JsonArray arr)
        {
            return [];
        }

        return arr
            .Select(v => v?.GetValue<string>() ?? string.Empty)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static Rectangle? ReadRectangle(JsonNode? node)
    {
        if (node is not JsonObject obj)
        {
            return null;
        }

        var x = ReadInt(obj, "X", int.MinValue);
        var y = ReadInt(obj, "Y", int.MinValue);
        var width = ReadInt(obj, "Width", 0);
        var height = ReadInt(obj, "Height", 0);
        if (x == int.MinValue || y == int.MinValue || width <= 0 || height <= 0)
        {
            return null;
        }

        return new Rectangle(x, y, width, height);
    }
}
