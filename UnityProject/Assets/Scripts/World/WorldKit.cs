using System.Collections.Generic;
using Electoral.Core;
using TMPro;
using UnityEngine;

namespace Electoral.World
{
    /// <summary>Whitebox helpers for the runtime-built props: primitives with a flat color, TMP text, billboards.</summary>
    public static class WorldKit
    {
        static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();
        static Shader lit;
        static Material lineMat;

        public static Material Mat(Color c)
        {
            if (Cache.TryGetValue(c, out var m) && m != null) return m;
            if (lit == null) lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(lit) { name = "Fx " + ColorUtility.ToHtmlStringRGB(c) };
            m.SetColor("_BaseColor", c); m.SetColor("_Color", c); m.SetFloat("_Smoothness", 0.15f);
            Cache[c] = m;
            return m;
        }

        public static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = Mat(color);
            Object.Destroy(go.GetComponent<Collider>());
            return go;
        }

        public static void Paint(Renderer r, Color c, MaterialPropertyBlock block)
        {
            if (r == null) return;
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c); block.SetColor("_Color", c);
            r.SetPropertyBlock(block);
        }

        public static TextMeshPro Text(Transform parent, string name, string text, float size, Color color, Vector3 localPos,
            TextAlignmentOptions align = TextAlignmentOptions.Center, float width = 10f, float height = 2f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<TextMeshPro>();
            t.text = TmpSafe.Fit(text); t.fontSize = size; t.color = color; t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.raycastTarget = false;
            t.rectTransform.sizeDelta = new Vector2(width, height);
            return t;
        }

        public static void SetText(TextMeshPro t, string text)
        {
            text = TmpSafe.Fit(text);
            if (t.text != text) t.text = text;
        }

        public static Color Of(Tone t)
        {
            switch (t)
            {
                case Tone.Green: return new Color(0.24f, 0.86f, 0.42f);
                case Tone.Blue: return new Color(0.20f, 0.52f, 0.95f);
                case Tone.Yellow: return new Color(1.00f, 0.80f, 0.20f);
                case Tone.Orange: return new Color(1.00f, 0.54f, 0.00f);
                case Tone.Red: return new Color(0.90f, 0.28f, 0.30f);
                case Tone.Purple: return new Color(0.60f, 0.40f, 0.90f);
                case Tone.Teal: return new Color(0.12f, 0.72f, 0.65f);
                case Tone.White: return new Color(0.95f, 0.95f, 0.95f);
                default: return new Color(0.60f, 0.62f, 0.66f);
            }
        }

        /// <summary>A line material for arcs and pulses (dashed when <paramref name="dashed"/>), shared.</summary>
        public static Material LineMaterial(bool dashed)
        {
            if (lineMat == null)
            {
                lineMat = new Material(Shader.Find("Sprites/Default")) { name = "Fx dashed line" };
                var tex = new Texture2D(8, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
                for (int i = 0; i < 8; i++) tex.SetPixel(i, 0, i < 5 ? Color.white : new Color(1, 1, 1, 0));
                tex.Apply();
                lineMat.mainTexture = tex;
            }
            return lineMat;
        }

        public static LineRenderer NewLine(Transform parent, string name, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = LineMaterial(true);
            lr.textureMode = LineTextureMode.Tile;
            lr.startWidth = lr.endWidth = width;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            go.SetActive(false);
            return lr;
        }
    }

    /// <summary>Faces the main camera (name tags, bubbles).</summary>
    public sealed class Billboard : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
