using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BS.SDKEditor
{
    /// <summary>
    /// Inspector for the BS/Mobile shaders: a render mode popup, then the shader's properties in sections. Every change
    /// runs <see cref="MobileShaders.SetupKeywordsAndRenderState"/>, the same setup the app runs on players' devices,
    /// and switching a material to a BS/Mobile shader converts it with <see cref="MobileShaders.ConvertInPlace(Material, Shader)"/>.
    /// </summary>
    public class BSMobileShaderGUI : ShaderGUI
    {
        static readonly GUIContent[] RenderModes =
        {
            new GUIContent("Opaque", "Solid. The cheapest."),
            new GUIContent("Cutout", "Solid, with holes where the base alpha is below Alpha Cutoff."),
            new GUIContent("Transparent", "Blended by the base alpha. Drawn after solid objects, without depth."),
            new GUIContent("Additive", "Adds its colour to what's behind it, for glows."),
            new GUIContent("Multiply", "Darkens what's behind it by its colour."),
        };

        static readonly GUIContent[] CullModes =
        {
            new GUIContent("Both Sides"), new GUIContent("Back Faces Only"), new GUIContent("Front Faces Only"),
        };

        // Texture -> the property shown on the same line.
        static readonly Dictionary<string, string> Pairs = new Dictionary<string, string>
        {
            { "_BaseMap", "_BaseColor" }, { "_BumpMap", "_BumpScale" }, { "_EmissionMap", "_EmissionColor" },
            { "_ParallaxMap", "_Parallax" }, { "_Matcap", "_MatcapColor" }, { "_ToonRamp", "_ShadowOffset" },
            { "_ShadowColorTex", "_ShadowColor" },
        };

        // Sections, in order. A property is drawn by the first section that lists it.
        static readonly (string title, string toggle, string[] properties)[] Sections =
        {
            ("Base", null, new[] { "_BaseMap", "_ScrollSpeed", "_AlphaOnly", "_VertexColor" }),
            ("Stereo", null, new[] { "_StereoLayout", "_SwapEyes" }),
            ("Normal Map", null, new[] { "_BumpMap" }),
            ("Surface", null, new[] { "_MaskMap", "_Metallic", "_Smoothness", "_OcclusionStrength", "_SpecularHighlights", "_EnvironmentReflections" }),
            ("Specular", null, new[] { "_SpecColor", "_GlossFromBaseAlpha" }),
            ("Parallax", null, new[] { "_ParallaxMap" }),
            ("Shading", null, new[] { "_LightingMode", "_ToonRamp", "_ShadowColorTex", "_ShadowColor", "_ShadowBorder", "_ShadowBlur", "_ShadowStrength", "_LightingMinLightBrightness", "_LightingCap" }),
            ("Highlight", null, new[] { "_SpecularStrength", "_SpecularColor", "_SpecularSize", "_SpecularBlur" }),
            ("Matcap", "_MatcapEnable", new[] { "_Matcap", "_MatcapIntensity", "_MatcapBorder", "_MatcapMode", "_MatcapMask", "_MatcapReplace", "_MatcapMultiply", "_MatcapAdd" }),
            ("Rim Light", "_EnableRimLighting", new[] { "_RimLightColor", "_RimWidth", "_RimBlur", "_RimPower", "_RimBrightness", "_RimStrength" }),
            ("Emission", null, new[] { "_EmissionMap" }),
            ("Outline", null, new[] { "_LineWidth", "_LineColor", "_OutlineMask" }),
            ("Wind", null, new[] { "_WindStrength", "_WindSpeed", "_WindMask" }),
        };

        static readonly GUIContent ScrollSpeed = new GUIContent("Scroll Speed",
            "Tiles a second added to the base map's UVs, after tiling and offset. The picture slides the other way: "
            + "a positive X slides it left, a positive Y down. 0 stands still.");

        // Drawn by the surface options or never shown.
        static readonly HashSet<string> Handled = new HashSet<string>
        {
            "_RenderMode", "_Cull", "_Cutoff", "_QueueOffset", "_SrcBlend", "_DstBlend", "_SrcBlendAlpha", "_DstBlendAlpha",
            "_ZWrite", "_AlphaToMask",
        };

        public override void OnGUI(MaterialEditor editor, MaterialProperty[] properties)
        {
            var byName = new Dictionary<string, MaterialProperty>();
            foreach (MaterialProperty p in properties)
                byName[p.name] = p;
            var drawn = new HashSet<string>(Handled);

            EditorGUI.BeginChangeCheck();

            DrawSurfaceOptions(editor, byName);

            foreach (var section in Sections)
                DrawSection(editor, byName, drawn, section.title, section.toggle, section.properties);

            // Anything this inspector doesn't know about, so nothing is hidden.
            bool otherHeader = false;
            foreach (MaterialProperty p in properties)
            {
                if (drawn.Contains(p.name) || (p.propertyFlags & UnityEngine.Rendering.ShaderPropertyFlags.HideInInspector) != 0)
                    continue;
                if (!otherHeader)
                {
                    Header("Other");
                    otherHeader = true;
                }
                editor.ShaderProperty(p, p.displayName);
            }

            Header("Advanced");
            if (byName.TryGetValue("_QueueOffset", out MaterialProperty queueOffset))
            {
                EditorGUI.BeginChangeCheck();
                EditorGUI.showMixedValue = queueOffset.hasMixedValue;
                int value = EditorGUILayout.IntSlider(new GUIContent("Sorting Priority", "Moves the render queue by up to 50 either way, to order transparent materials."),
                    (int)queueOffset.floatValue, -50, 50);
                EditorGUI.showMixedValue = false;
                if (EditorGUI.EndChangeCheck())
                    queueOffset.floatValue = value;
            }
            editor.EnableInstancingField();

            if (EditorGUI.EndChangeCheck())
                SetupAll(editor);
        }

        void DrawSurfaceOptions(MaterialEditor editor, Dictionary<string, MaterialProperty> byName)
        {
            Header("Surface Options");
            if (byName.TryGetValue("_RenderMode", out MaterialProperty renderMode))
                Popup(editor, renderMode, new GUIContent("Render Mode"), RenderModes);
            if (byName.TryGetValue("_Cull", out MaterialProperty cull))
                Popup(editor, cull, new GUIContent("Render Face"), CullModes);
            bool cutout = renderMode != null && !renderMode.hasMixedValue && Mathf.RoundToInt(renderMode.floatValue) == (int)MobileShaders.RenderMode.Cutout;
            if (cutout && byName.TryGetValue("_Cutoff", out MaterialProperty cutoff))
                editor.ShaderProperty(cutoff, cutoff.displayName);
        }

        static void DrawSection(MaterialEditor editor, Dictionary<string, MaterialProperty> byName, HashSet<string> drawn,
            string title, string toggle, string[] names)
        {
            MaterialProperty toggleProperty = null;
            if (toggle != null)
                byName.TryGetValue(toggle, out toggleProperty);
            bool any = toggleProperty != null;
            foreach (string name in names)
                any |= byName.ContainsKey(name) && !drawn.Contains(name);
            if (!any)
                return;

            Header(title);
            if (toggleProperty != null)
            {
                drawn.Add(toggle);
                editor.ShaderProperty(toggleProperty, "Enable");
                if (!toggleProperty.hasMixedValue && toggleProperty.floatValue < 0.5f)
                {
                    foreach (string name in names)
                        drawn.Add(name);
                    return;
                }
            }

            foreach (string name in names)
            {
                if (drawn.Contains(name) || !byName.TryGetValue(name, out MaterialProperty p))
                    continue;
                drawn.Add(name);

                if (name == "_ToonRamp" && byName.TryGetValue("_LightingMode", out MaterialProperty mode) && !mode.hasMixedValue
                    && Mathf.RoundToInt(mode.floatValue) != 0)
                {
                    // Ramp only for Ramp Texture; blur and border only for Step.
                    drawn.Add("_ShadowOffset");
                    continue;
                }
                if ((name == "_ShadowBorder" || name == "_ShadowBlur") && byName.TryGetValue("_LightingMode", out MaterialProperty stepMode)
                    && !stepMode.hasMixedValue && Mathf.RoundToInt(stepMode.floatValue) != 1)
                    continue;

                if (name == "_ScrollSpeed")
                {
                    // Only X and Y are read.
                    EditorGUI.showMixedValue = p.hasMixedValue;
                    EditorGUI.BeginChangeCheck();
                    Vector2 speed = EditorGUILayout.Vector2Field(ScrollSpeed, p.vectorValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        editor.RegisterPropertyChangeUndo(ScrollSpeed.text);
                        p.vectorValue = new Vector4(speed.x, speed.y, 0f, 0f);
                    }
                    EditorGUI.showMixedValue = false;
                    continue;
                }

                if (p.propertyType == UnityEngine.Rendering.ShaderPropertyType.Texture)
                {
                    MaterialProperty pair = null;
                    if (Pairs.TryGetValue(name, out string pairName) && byName.TryGetValue(pairName, out pair))
                        drawn.Add(pairName);
                    editor.TexturePropertySingleLine(new GUIContent(p.displayName), p, pair);
                    if (name == "_BaseMap")
                        editor.TextureScaleOffsetProperty(p);
                    // Whether a lightmap bake takes the emission as light, on the shaders the bake can read (a Meta pass).
                    if (name == "_EmissionMap" && HasMetaPass(editor.target as Material))
                        editor.LightmapEmissionFlagsProperty(MaterialEditor.kMiniTextureFieldLabelIndentLevel, true);
                }
                else
                {
                    editor.ShaderProperty(p, p.displayName);
                }
            }
        }

        static bool HasMetaPass(Material material)
        {
            if (material == null)
                return false;
            for (int i = 0; i < material.passCount; i++)
                if (string.Equals(material.GetPassName(i), "Meta", System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        static void Popup(MaterialEditor editor, MaterialProperty property, GUIContent label, GUIContent[] options)
        {
            EditorGUI.showMixedValue = property.hasMixedValue;
            int current = Mathf.Clamp(Mathf.RoundToInt(property.floatValue), 0, options.Length - 1);
            EditorGUI.BeginChangeCheck();
            int chosen = EditorGUILayout.Popup(label, current, options);
            if (EditorGUI.EndChangeCheck())
            {
                editor.RegisterPropertyChangeUndo(label.text);
                property.floatValue = chosen;
            }
            EditorGUI.showMixedValue = false;
        }

        static void Header(string title)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        static void SetupAll(MaterialEditor editor)
        {
            Undo.RecordObjects(editor.targets, "Material Setup");
            foreach (Object target in editor.targets)
                if (target is Material material)
                    MobileShaders.SetupKeywordsAndRenderState(material);
        }

        public override void ValidateMaterial(Material material)
        {
            MobileShaders.SetupKeywordsAndRenderState(material);
        }

        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            // Carries the old material's look over, as the app does on Quest.
            if (!MobileShaders.ConvertInPlace(material, newShader))
            {
                base.AssignNewShaderToMaterial(material, oldShader, newShader);
                MobileShaders.SetupKeywordsAndRenderState(material);
            }
        }
    }
}
