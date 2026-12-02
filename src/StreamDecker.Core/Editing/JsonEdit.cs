using System.Text.Json;
using System.Text.Json.Nodes;

namespace StreamDecker.Core.Editing;

public static class JsonEdit
{
    /// <summary>
    /// Sets a property keeping the object's keys in ordinal order, which is how the Stream Deck app
    /// (QJsonObject) writes them.
    /// </summary>
    public static void SetSorted(JsonObject obj, string name, JsonNode? value)
    {
        if (obj.ContainsKey(name))
        {
            obj[name] = value;
            return;
        }

        var later = obj.Where(p => string.CompareOrdinal(p.Key, name) > 0).ToList();
        foreach (var (key, _) in later)
            obj.Remove(key);
        obj[name] = value;
        foreach (var (key, node) in later)
            obj[key] = node;
    }

    /// <summary>Visits every string value in the tree; the callback's return value replaces it.</summary>
    public static void RewriteStrings(JsonNode? node, Func<string, string> rewrite)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var name in obj.Select(p => p.Key).ToList())
                {
                    if (obj[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String)
                    {
                        var before = value.GetValue<string>();
                        var after = rewrite(before);
                        if (before != after)
                            obj[name] = after;
                    }
                    else
                    {
                        RewriteStrings(obj[name], rewrite);
                    }
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value && value.GetValueKind() == JsonValueKind.String)
                    {
                        var before = value.GetValue<string>();
                        var after = rewrite(before);
                        if (before != after)
                            array[i] = after;
                    }
                    else
                    {
                        RewriteStrings(array[i], rewrite);
                    }
                }
                break;
        }
    }

    public static IEnumerable<string> Strings(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (_, child) in obj)
                {
                    foreach (var s in Strings(child))
                        yield return s;
                }
                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    foreach (var s in Strings(child))
                        yield return s;
                }
                break;
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                yield return value.GetValue<string>();
                break;
        }
    }
}
