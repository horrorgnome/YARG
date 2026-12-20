#nullable enable

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using YARG.Core;

namespace YARG.Career
{
    /// <summary>
    /// A number that can be the same on every difficulty (<c>4</c>) or differ
    /// per difficulty (<c>{ "easy": 3, "expert": 4 }</c>). Difficulties left out
    /// fall back to <c>"default"</c>, if given.
    /// </summary>
    [JsonConverter(typeof(DifficultyValueConverter))]
    public class DifficultyValue
    {
        public int? All;
        public int? Default;
        public Dictionary<Difficulty, int> PerDifficulty = new();

        public int? Get(Difficulty difficulty)
        {
            if (PerDifficulty.TryGetValue(difficulty, out int value))
            {
                return value;
            }

            return All ?? Default;
        }

        public static DifficultyValue Of(int value) => new() { All = value };
    }

    public class DifficultyValueConverter : JsonConverter<DifficultyValue>
    {
        public override DifficultyValue? ReadJson(JsonReader reader, Type objectType, DifficultyValue? existingValue,
            bool hasExistingValue, JsonSerializer serializer)
        {
            var token = JToken.Load(reader);
            switch (token.Type)
            {
                case JTokenType.Null:
                    return null;
                case JTokenType.Integer:
                case JTokenType.Float:
                    return DifficultyValue.Of(token.Value<int>());
                case JTokenType.Object:
                {
                    var value = new DifficultyValue();
                    foreach (var property in ((JObject) token).Properties())
                    {
                        int number = property.Value.Value<int>();
                        if (string.Equals(property.Name, "default", StringComparison.OrdinalIgnoreCase))
                        {
                            value.Default = number;
                        }
                        else if (Enum.TryParse<Difficulty>(property.Name, true, out var difficulty))
                        {
                            value.PerDifficulty[difficulty] = number;
                        }
                        else
                        {
                            throw new FormatException($"'{property.Name}' isn't a difficulty. Use easy, medium, hard, expert or default.");
                        }
                    }

                    return value;
                }
                default:
                    throw new FormatException("Expected a number or { \"easy\": 3, ... }.");
            }
        }

        public override void WriteJson(JsonWriter writer, DifficultyValue? value, JsonSerializer serializer)
        {
            if (value is null)
            {
                writer.WriteNull();
                return;
            }

            if (value.All is not null)
            {
                writer.WriteValue(value.All.Value);
                return;
            }

            writer.WriteStartObject();
            if (value.Default is not null)
            {
                writer.WritePropertyName("default");
                writer.WriteValue(value.Default.Value);
            }

            foreach (var pair in value.PerDifficulty)
            {
                writer.WritePropertyName(pair.Key.ToString().ToLowerInvariant());
                writer.WriteValue(pair.Value);
            }

            writer.WriteEndObject();
        }
    }
}
