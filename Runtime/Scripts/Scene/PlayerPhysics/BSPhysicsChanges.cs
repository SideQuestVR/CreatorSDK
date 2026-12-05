using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BS
{
    /// <summary>What a zone, component or signed change makes of some settings: their keys and values, all of them valid.</summary>
    public sealed class BSPhysicsChanges
    {
        public static readonly BSPhysicsChanges None = new BSPhysicsChanges(new Dictionary<string, float>());

        readonly Dictionary<string, float> _values;

        BSPhysicsChanges(Dictionary<string, float> values) => _values = values;

        public int Count => _values.Count;
        public IReadOnlyDictionary<string, float> Values => _values;
        public bool TryGet(string key, out float value) => _values.TryGetValue(key, out value);

        /// <summary>All of it, or null with the key that is not one of these settings or has no value it can take.</summary>
        public static BSPhysicsChanges Strict(IEnumerable<KeyValuePair<string, object>> given, out string badKey)
        {
            var changes = Read(given, out var bad);
            badKey = bad.Count > 0 ? bad[0] : null;
            return bad.Count > 0 ? null : changes;
        }

        /// <summary>What of it is valid; the rest is named in <paramref name="bad"/>.</summary>
        public static BSPhysicsChanges Read(IEnumerable<KeyValuePair<string, object>> given, out List<string> bad)
        {
            bad = new List<string>();
            var values = new Dictionary<string, float>(StringComparer.Ordinal);
            if (given != null)
                foreach (var pair in given)
                {
                    if (BSPhysicsSetting.TryGet(pair.Key, out var setting) && setting.TryRead(pair.Value, out float value)) values[pair.Key] = value;
                    else bad.Add(pair.Key ?? "");
                }
            return values.Count == 0 ? None : new BSPhysicsChanges(values);
        }

        /// <summary>"physics_gravity=0;enable_spider_man=on": how a component keeps them and how they cross to the page.</summary>
        public static BSPhysicsChanges Parse(string text, out List<string> bad)
        {
            var given = new List<KeyValuePair<string, object>>();
            if (!string.IsNullOrEmpty(text))
                foreach (var part in text.Split(';'))
                {
                    string entry = part.Trim();
                    if (entry.Length == 0) continue;
                    int at = entry.IndexOf('=');
                    string key = (at < 0 ? entry : entry.Substring(0, at)).Trim(), value = at < 0 ? "" : entry.Substring(at + 1).Trim();
                    given.Add(new KeyValuePair<string, object>(key, Switch(key, ReadWord(value))));
                }
            return Read(given, out bad);
        }

        /// <summary>
        /// A page's or the Inspector's text: a JSON object (<c>{"physics_gravity": 1.6}</c>, what a page's object
        /// becomes on the wire) or <see cref="Parse"/>'s form. A switch takes true/false, on/off or 1/0.
        /// </summary>
        public static BSPhysicsChanges ParseAny(string text, out List<string> bad)
        {
            string trimmed = text?.Trim() ?? "";
            if (!trimmed.StartsWith("{", StringComparison.Ordinal)) return Parse(trimmed, out bad);
            var given = new List<KeyValuePair<string, object>>();
            try
            {
                var json = Newtonsoft.Json.Linq.JObject.Parse(trimmed);
                foreach (var property in json.Properties())
                {
                    object value = null;
                    var token = property.Value;
                    switch (token.Type)
                    {
                        case Newtonsoft.Json.Linq.JTokenType.Boolean: value = (bool)token; break;
                        case Newtonsoft.Json.Linq.JTokenType.Integer:
                        case Newtonsoft.Json.Linq.JTokenType.Float: value = (double)token; break;
                        case Newtonsoft.Json.Linq.JTokenType.String: value = ReadWord((string)token); break;
                    }
                    given.Add(new KeyValuePair<string, object>(property.Name, Switch(property.Name, value)));
                }
            }
            catch (Exception)
            {
                bad = new List<string> { trimmed.Length > 40 ? trimmed.Substring(0, 40) + "..." : trimmed };
                return None;
            }
            return Read(given, out bad);
        }

        static object ReadWord(string value)
        {
            value = value.Trim();
            if (value == "on" || value == "true") return true;
            if (value == "off" || value == "false") return false;
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? (object)number : value;
        }

        // A switch also takes 1 or 0 (an Inspector or a graph often has only a number).
        static object Switch(string key, object value)
        {
            if (value is double number && BSPhysicsSetting.TryGet(key, out var setting) && setting.IsSwitch && (number == 0d || number == 1d))
                return number == 1d;
            return value;
        }

        /// <summary>In the settings' own order, so equal changes have equal text.</summary>
        public override string ToString()
        {
            var text = new StringBuilder();
            foreach (var setting in BSPhysicsSetting.All)
            {
                if (!_values.TryGetValue(setting.Key, out float value)) continue;
                if (text.Length > 0) text.Append(';');
                text.Append(setting.Key).Append('=').Append(setting.IsSwitch ? value > 0f ? "on" : "off" : value.ToString("R", CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }
    }
}
