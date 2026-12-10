using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace BS
{
    /// <summary>
    /// <see cref="BSMaterial"/>'s <c>shaderProperties</c>: a JSON object of shader property name to value, written onto a
    /// BS/Mobile material after the material's own fields. A number for a Float, Range or Int, true/false for a toggle, an
    /// array of three or four numbers for a Color or Vector, and a texture reference (as BSMaterial's texture field takes)
    /// for a 2D texture. For example <c>{"_Smoothness":0.8,"_EmissionColor":[1,0.5,0,1],"_Matcap":"cc0:..."}</c>.
    ///
    /// The text comes from other players, so <see cref="Read"/> keeps only what the shader declares with a matching type,
    /// clamps a Range to its limits, makes a toggle 0 or 1 and an Enum one of its values, and never takes the blend,
    /// depth-write or alpha-to-coverage properties: those follow from <c>_RenderMode</c>
    /// (<see cref="MobileShaders.SetupKeywordsAndRenderState"/>). Of the other hidden properties only <c>_RenderMode</c>,
    /// <c>_Cull</c> and <c>_QueueOffset</c> are taken. The properties BSMaterial's own fields write (base map, base colour,
    /// normal map and its scale) are left to those fields. Names the shader doesn't declare are skipped, not refused, so
    /// one map can be kept while the shader changes. Never throws.
    /// </summary>
    public static class ShaderPropertyMap
    {
        /// <summary>Longer text is ignored whole.</summary>
        public const int MaxLength = 16384;
        /// <summary>Entries past this many are ignored.</summary>
        public const int MaxEntries = 64;
        const int MaxNameLength = 64;
        const int MaxReferenceLength = 2048;
        const float MaxHdr = 16f;
        const float MaxVector = 1000f;
        const int QueueOffsetLimit = 50;

        public enum Kind
        {
            Float,
            Color,
            Vector,
            Texture,
        }

        public struct Entry
        {
            public string Name;
            public int Id;
            public Kind Kind;
            public float Float;
            public Vector4 Vector;
            public string Texture;
            /// <summary>For a texture: sampled as data (masks, height) rather than colour.</summary>
            public bool Linear;
        }

        /// <summary>Set from _RenderMode by SetupKeywordsAndRenderState; never from the map.</summary>
        static readonly HashSet<string> Refused = new HashSet<string>(StringComparer.Ordinal)
        {
            "_SrcBlend", "_DstBlend", "_SrcBlendAlpha", "_DstBlendAlpha", "_ZWrite", "_AlphaToMask",
        };

        /// <summary>Written by BSMaterial's own fields.</summary>
        static readonly HashSet<string> OwnedByFields = new HashSet<string>(StringComparer.Ordinal)
        {
            "_BaseMap", "_MainTex", "_BaseColor", "_Color", "_BumpMap", "_BumpScale",
        };

        /// <summary>Hidden in the shaders' inspector, and still the creator's to choose.</summary>
        static readonly HashSet<string> HiddenAllowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "_RenderMode", "_Cull", "_QueueOffset",
        };

        static readonly List<Entry> None = new List<Entry>(0);

        /// <summary>The entries of <paramref name="json"/> that <paramref name="shader"/> can take, in the text's order.</summary>
        public static List<Entry> Read(string json, Shader shader)
        {
            if (shader == null || string.IsNullOrEmpty(json) || json.Length > MaxLength)
                return None;
            JObject map = Parse(json);
            if (map == null)
                return None;

            var entries = new List<Entry>();
            int seen = 0;
            foreach (var pair in map)
            {
                if (++seen > MaxEntries)
                    break;
                try
                {
                    if (TryRead(shader, pair.Key, pair.Value, out Entry entry))
                        entries.Add(entry);
                }
                catch (Exception)
                {
                    // A value Newtonsoft holds in a form nothing here expected: skipped like any other bad entry.
                }
            }
            return entries;
        }

        static JObject Parse(string json)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json)))
                {
                    reader.MaxDepth = 3;
                    reader.DateParseHandling = DateParseHandling.None;
                    reader.FloatParseHandling = FloatParseHandling.Double;
                    var token = JToken.ReadFrom(reader);
                    return token as JObject;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        static bool TryRead(Shader shader, string name, JToken value, out Entry entry)
        {
            entry = default;
            if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength || value == null)
                return false;
            if (Refused.Contains(name) || OwnedByFields.Contains(name))
                return false;

            int index;
            try
            {
                index = shader.FindPropertyIndex(name);
            }
            catch (Exception)
            {
                return false;
            }
            if (index < 0)
                return false;
            var flags = shader.GetPropertyFlags(index);
            if ((flags & ShaderPropertyFlags.HideInInspector) != 0 && !HiddenAllowed.Contains(name))
                return false;

            entry.Name = name;
            entry.Id = shader.GetPropertyNameId(index);
            switch (shader.GetPropertyType(index))
            {
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                case ShaderPropertyType.Int:
                    entry.Kind = Kind.Float;
                    return TryFloat(shader, index, name, value, out entry.Float);
                case ShaderPropertyType.Color:
                    entry.Kind = Kind.Color;
                    return TryColor(value, (flags & ShaderPropertyFlags.HDR) != 0, out entry.Vector);
                case ShaderPropertyType.Vector:
                    entry.Kind = Kind.Vector;
                    return TryVector(value, out entry.Vector);
                case ShaderPropertyType.Texture:
                    entry.Kind = Kind.Texture;
                    if (shader.GetPropertyTextureDimension(index) != TextureDimension.Tex2D || value.Type != JTokenType.String)
                        return false;
                    entry.Texture = (string)value;
                    if (entry.Texture.Length > MaxReferenceLength)
                        return false;
                    entry.Linear = (flags & ShaderPropertyFlags.Normal) != 0
                        || name.IndexOf("Mask", StringComparison.Ordinal) >= 0
                        || name.IndexOf("Parallax", StringComparison.Ordinal) >= 0;
                    return true;
                default:
                    return false;
            }
        }

        static bool TryNumber(JToken value, out float number)
        {
            number = 0f;
            switch (value.Type)
            {
                case JTokenType.Integer:
                case JTokenType.Float:
                    // A whole number past 64 bits is held as a BigInteger, which Value<double>() can't convert.
                    if (value is JValue held && held.Value is System.Numerics.BigInteger)
                        return false;
                    double d = value.Value<double>();
                    if (double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d) > 1e6)
                        return false;
                    number = (float)d;
                    return true;
                case JTokenType.Boolean:
                    number = value.Value<bool>() ? 1f : 0f;
                    return true;
                default:
                    return false;
            }
        }

        static bool TryFloat(Shader shader, int index, string name, JToken value, out float number)
        {
            if (!TryNumber(value, out number))
                return false;

            if (name == "_RenderMode")
            {
                number = Mathf.Clamp(Mathf.Round(number), 0f, (float)MobileShaders.RenderMode.Multiply);
                return true;
            }
            if (name == "_Cull")
            {
                number = Mathf.Clamp(Mathf.Round(number), 0f, 2f);
                return true;
            }
            if (name == "_QueueOffset")
            {
                number = Mathf.Clamp(Mathf.Round(number), -QueueOffsetLimit, QueueOffsetLimit);
                return true;
            }

            string[] attributes = shader.GetPropertyAttributes(index) ?? Array.Empty<string>();
            foreach (var attribute in attributes)
            {
                if (attribute == null)
                    continue;
                if (attribute == "ToggleUI" || attribute == "Toggle" || attribute.StartsWith("Toggle(", StringComparison.Ordinal))
                {
                    number = number >= 0.5f ? 1f : 0f;
                    return true;
                }
                if (attribute.StartsWith("Enum(", StringComparison.Ordinal))
                {
                    var values = EnumValues(attribute);
                    if (values.Count == 0)
                    {
                        // An enum named by type: its values aren't listed here, so only whole numbers.
                        number = Mathf.Round(number);
                        return true;
                    }
                    float rounded = Mathf.Round(number);
                    if (!values.Contains(rounded))
                        return false;
                    number = rounded;
                    return true;
                }
            }

            var type = shader.GetPropertyType(index);
            if (type == ShaderPropertyType.Range)
            {
                Vector2 limits = shader.GetPropertyRangeLimits(index);
                number = Mathf.Clamp(number, Mathf.Min(limits.x, limits.y), Mathf.Max(limits.x, limits.y));
            }
            else if (type == ShaderPropertyType.Int)
            {
                number = Mathf.Round(number);
            }
            return true;
        }

        /// <summary>The values of <c>Enum(Name, 0, Other, 1)</c>: every second item.</summary>
        static List<float> EnumValues(string attribute)
        {
            var values = new List<float>();
            int open = attribute.IndexOf('('), close = attribute.LastIndexOf(')');
            if (open < 0 || close <= open)
                return values;
            var parts = attribute.Substring(open + 1, close - open - 1).Split(',');
            for (int i = 1; i < parts.Length; i += 2)
            {
                if (float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                    values.Add(v);
            }
            return values;
        }

        static bool TryComponents(JToken value, int min, out Vector4 vector, Vector4 fill)
        {
            vector = fill;
            if (!(value is JArray array) || array.Count < min || array.Count > 4)
                return false;
            for (int i = 0; i < array.Count; i++)
            {
                if (array[i].Type == JTokenType.Boolean || !TryNumber(array[i], out float component))
                    return false;
                vector[i] = component;
            }
            return true;
        }

        static bool TryColor(JToken value, bool hdr, out Vector4 color)
        {
            if (!TryComponents(value, 3, out color, new Vector4(0f, 0f, 0f, 1f)))
                return false;
            float max = hdr ? MaxHdr : 1f;
            for (int i = 0; i < 3; i++)
                color[i] = Mathf.Clamp(color[i], 0f, max);
            color.w = Mathf.Clamp01(color.w);
            return true;
        }

        static bool TryVector(JToken value, out Vector4 vector)
        {
            if (!TryComponents(value, 2, out vector, Vector4.zero))
                return false;
            for (int i = 0; i < 4; i++)
                vector[i] = Mathf.Clamp(vector[i], -MaxVector, MaxVector);
            return true;
        }
    }
}
