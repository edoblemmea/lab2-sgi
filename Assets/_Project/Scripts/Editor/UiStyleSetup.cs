using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace Espectros.EditorTools
{
    // Menú Espectros > Aplicar estilo de texto: Ectoplasma (propuesta A, la elegida) o Expediente (propuesta F).
    // Expediente:
    // Crea las fuentes de TextMeshPro (Special Elite para títulos, Courier Prime Bold para el texto),
    // sus materiales con contorno y sombra para leerse sobre la habitación real, y las aplica al HUD,
    // al tutorial (con ficha de papel detrás) y al menú de muñeca de la escena abierta.
    public static class UiStyleSetup
    {
        const string Fonts = "Assets/_Project/Fonts";

        static readonly Color Cream = new Color(0.98f, 0.95f, 0.87f);
        static readonly Color Ink = new Color(0.17f, 0.14f, 0.09f);
        static readonly Color StampRed = new Color(0.70f, 0.22f, 0.18f);
        static readonly Color Paper = new Color(0.94f, 0.89f, 0.78f);
        static readonly Color PaperDark = new Color(0.86f, 0.79f, 0.64f);

        // Caracteres que se meten en el atlas desde el principio (el resto se añade solo al usarse)
        const string Charset = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~" +
                               "¡¿ÁÉÍÓÚÜÑáéíóúüñ·ºª€";

        [MenuItem("Espectros/Aplicar estilo de texto: Expediente")]
        public static void ApplyExpediente()
        {
            var title = EnsureFontAsset("SpecialElite-Regular.ttf", "SpecialElite SDF");
            var body = EnsureFontAsset("CourierPrime-Bold.ttf", "CourierPrime-Bold SDF");
            if (title == null || body == null)
            {
                EditorUtility.DisplayDialog("Espectros", "No encuentro las fuentes en Assets/_Project/Fonts.", "Vale");
                return;
            }

            // Materiales: contorno oscuro y sombra para el texto sobre el passthrough; sin contorno para la tinta sobre papel
            var hudMat = EnsureMaterial(body, "CourierPrime HUD", m => Outline(m, 0.22f, new Color(0.08f, 0.06f, 0.04f, 1f), true));
            var titleMat = EnsureMaterial(title, "SpecialElite Title", m => Outline(m, 0.18f, new Color(0.08f, 0.06f, 0.04f, 1f), true));
            var inkMat = EnsureMaterial(body, "CourierPrime Ink", m => Outline(m, 0f, Color.clear, false));
            var paperMat = EnsurePaperMaterial();
            AssetDatabase.SaveAssets();

            int changed = 0;

            // HUD (textos 3D delante de la cámara)
            foreach (var t in Object.FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include))
            {
                switch (t.gameObject.name)
                {
                    case "StatusText":
                    case "GestureDebugText":
                        Apply(t, body, hudMat, Cream);
                        t.fontStyle = FontStyles.Normal;
                        changed++;
                        break;
                    case "MessageText":
                        Apply(t, title, titleMat, Cream);
                        t.lineSpacing = -10f;
                        changed++;
                        break;
                    case "TutorialText":
                        Apply(t, body, inkMat, Ink);
                        t.fontSize = 0.36f;
                        t.transform.localRotation = Quaternion.Euler(0f, 0f, -1.2f);
                        AddCard(t, paperMat);
                        changed++;
                        break;
                }
            }

            // Menú de muñeca (UI)
            var menu = Object.FindAnyObjectByType<WristMenu>(FindObjectsInactive.Include);
            if (menu != null)
            {
                var panel = menu.transform.Find("Panel");
                if (panel != null)
                {
                    foreach (var img in panel.GetComponentsInChildren<Image>(true))
                    {
                        Undo.RecordObject(img, "Estilo Expediente");
                        img.color = img.gameObject.name == "Background" ? Paper : PaperDark;
                    }
                    foreach (var b in panel.GetComponentsInChildren<Button>(true))
                    {
                        var colors = b.colors;
                        colors.highlightedColor = new Color(1f, 0.97f, 0.88f);
                        colors.selectedColor = new Color(1f, 0.97f, 0.88f);
                        colors.pressedColor = new Color(1f, 0.85f, 0.75f);
                        b.colors = colors;
                    }
                    foreach (var t in panel.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        Undo.RecordObject(t, "Estilo Expediente");
                        bool isTitle = t.gameObject.name == "Title";
                        t.font = isTitle ? title : body;
                        t.fontSharedMaterial = isTitle ? title.material : body.material;
                        t.color = isTitle ? StampRed : Ink;
                        if (isTitle) { t.text = "Caza de fantasmas"; t.characterSpacing = 0f; }
                        else t.alignment = TextAlignmentOptions.Center;
                        if (t.transform.parent != null && t.transform.parent.name == "Btn_Restart") t.text = "Reiniciar ronda";
                        changed++;
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Espectros] Estilo Expediente aplicado a {changed} textos. Guarda la escena (Ctrl+S).");
        }

        // ---------- Propuesta A: Ectoplasma ----------
        // Creepster (letras que gotean) en verde ectoplasma solo para los mensajes grandes y el título del menú;
        // el resto en Nunito ExtraBold blanco con contorno oscuro para leerse sobre la habitación real.

        static readonly Color Ecto = new Color(0.725f, 1f, 0.604f);          // #b9ff9a
        static readonly Color EctoWhite = new Color(0.95f, 1f, 0.94f);       // #f2fff0
        static readonly Color EctoPanel = new Color(0.055f, 0.125f, 0.055f, 0.82f);
        static readonly Color EctoButton = new Color(0.25f, 0.55f, 0.22f, 0.55f);

        [MenuItem("Espectros/Aplicar estilo de texto: Ectoplasma")]
        public static void ApplyEctoplasma()
        {
            var title = EnsureFontAsset("Creepster-Regular.ttf", "Creepster SDF");
            var body = EnsureFontAsset("Nunito-ExtraBold.ttf", "Nunito-ExtraBold SDF");
            if (title == null || body == null)
            {
                EditorUtility.DisplayDialog("Espectros", "No encuentro Creepster o Nunito en Assets/_Project/Fonts.", "Vale");
                return;
            }

            // Mensajes: contorno verde oscuro y un halo verde suave (underlay sin desplazamiento)
            var titleMat = EnsureMaterial(title, "Creepster Glow", m =>
            {
                Outline(m, 0.15f, new Color(0.04f, 0.16f, 0.03f, 1f), false);
                Glow(m, new Color(0.47f, 1f, 0.43f, 0.55f));
            });
            var hudMat = EnsureMaterial(body, "Nunito HUD", m => Outline(m, 0.25f, new Color(0f, 0f, 0f, 1f), true));
            AssetDatabase.SaveAssets();

            int changed = 0;
            foreach (var t in Object.FindObjectsByType<TextMeshPro>(FindObjectsInactive.Include))
            {
                switch (t.gameObject.name)
                {
                    case "StatusText":
                        Apply(t, body, hudMat, EctoWhite);
                        t.fontStyle = FontStyles.Normal;
                        Fit(t, 0.23f, new Vector2(1.3f, 0.12f), 0.12f, 0.26f);
                        changed++;
                        break;
                    case "GestureDebugText":
                        Apply(t, body, hudMat, EctoWhite);
                        t.fontStyle = FontStyles.Normal;
                        changed++;
                        break;
                    case "MessageText":
                        Apply(t, title, titleMat, Ecto);
                        t.characterSpacing = 3f;
                        t.lineSpacing = 0f;
                        Fit(t, 0.07f, new Vector2(1.2f, 0.18f), 0.3f, 0.8f);
                        changed++;
                        break;
                    case "TutorialText":
                        Apply(t, body, hudMat, EctoWhite);
                        t.transform.localRotation = Quaternion.identity;
                        RemoveCard(t);
                        Fit(t, -0.15f, new Vector2(1.1f, 0.3f), 0.16f, 0.38f);
                        changed++;
                        break;
                }
            }

            var menu = Object.FindAnyObjectByType<WristMenu>(FindObjectsInactive.Include);
            if (menu != null)
            {
                var panel = menu.transform.Find("Panel");
                if (panel != null)
                {
                    foreach (var img in panel.GetComponentsInChildren<Image>(true))
                    {
                        Undo.RecordObject(img, "Estilo Ectoplasma");
                        img.color = img.gameObject.name == "Background" ? EctoPanel : EctoButton;
                    }
                    foreach (var b in panel.GetComponentsInChildren<Button>(true))
                    {
                        var colors = b.colors;
                        colors.highlightedColor = new Color(0.8f, 1f, 0.75f);
                        colors.selectedColor = new Color(0.8f, 1f, 0.75f);
                        colors.pressedColor = new Color(0.55f, 1f, 0.5f);
                        b.colors = colors;
                    }
                    foreach (var t in panel.GetComponentsInChildren<TextMeshProUGUI>(true))
                    {
                        Undo.RecordObject(t, "Estilo Ectoplasma");
                        bool isTitle = t.gameObject.name == "Title";
                        t.font = isTitle ? title : body;
                        t.fontSharedMaterial = isTitle ? title.material : body.material;
                        t.color = isTitle ? Ecto : EctoWhite;
                        if (isTitle) { t.text = "Caza de fantasmas"; t.characterSpacing = 5f; }
                        else t.alignment = TextAlignmentOptions.Center;
                        if (t.transform.parent != null && t.transform.parent.name == "Btn_Restart") t.text = "Reiniciar ronda";
                        changed++;
                    }
                }
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log($"[Espectros] Estilo Ectoplasma aplicado a {changed} textos. Guarda la escena (Ctrl+S).");
        }

        // Cada texto del HUD en su franja (sin solaparse) y con tamaño automático para que siempre quepa en ella
        static void Fit(TextMeshPro t, float y, Vector2 rect, float minSize, float maxSize)
        {
            Undo.RecordObject(t.transform, "Estilo Ectoplasma");
            var p = t.transform.localPosition;
            t.transform.localPosition = new Vector3(p.x, y, p.z);
            t.rectTransform.sizeDelta = rect;
            t.enableAutoSizing = true;
            t.fontSizeMin = minSize;
            t.fontSizeMax = maxSize;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Overflow;
            t.alignment = TextAlignmentOptions.Center;
            EditorUtility.SetDirty(t);
        }

        // Quita la ficha de papel del estilo Expediente (si estaba)
        static void RemoveCard(TextMeshPro t)
        {
            var card = t.transform.Find("Card");
            if (card != null) Undo.DestroyObjectImmediate(card.gameObject);
            var tc = t.GetComponent<TextCard>();
            if (tc != null) Undo.DestroyObjectImmediate(tc);
        }

        static void Glow(Material m, Color color)
        {
            if (!m.HasProperty("_UnderlayColor")) return;
            m.EnableKeyword("UNDERLAY_ON");
            m.SetColor("_UnderlayColor", color);
            m.SetFloat("_UnderlayOffsetX", 0f);
            m.SetFloat("_UnderlayOffsetY", 0f);
            if (m.HasProperty("_UnderlayDilate")) m.SetFloat("_UnderlayDilate", 0.4f);
            m.SetFloat("_UnderlaySoftness", 0.8f);
        }

        static void Apply(TMP_Text t, TMP_FontAsset font, Material mat, Color color)
        {
            Undo.RecordObject(t, "Estilo Expediente");
            t.font = font;
            t.fontSharedMaterial = mat;
            t.color = color;
            EditorUtility.SetDirty(t);
        }

        static void AddCard(TextMeshPro t, Material paper)
        {
            var card = t.GetComponent<TextCard>();
            if (card == null) card = Undo.AddComponent<TextCard>(t.gameObject);
            var existing = t.transform.Find("Card");
            GameObject quad;
            if (existing != null) quad = existing.gameObject;
            else
            {
                quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Card";
                Object.DestroyImmediate(quad.GetComponent<Collider>());
                quad.transform.SetParent(t.transform, false);
                Undo.RegisterCreatedObjectUndo(quad, "Ficha de papel");
            }
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = paper;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var so = new SerializedObject(card);
            so.FindProperty("card").objectReferenceValue = r;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- Fuentes y materiales ----------

        static TMP_FontAsset EnsureFontAsset(string ttf, string name)
        {
            string path = $"{Fonts}/{name}.asset";
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (fa != null) return fa;

            var font = AssetDatabase.LoadAssetAtPath<Font>($"{Fonts}/{ttf}");
            if (font == null) { Debug.LogError($"[Espectros] No encuentro {Fonts}/{ttf}"); return null; }

            // Atlas dinámico: los caracteres que falten se añaden solos al usarse (también en el casco)
            fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic);
            fa.name = name;
            AssetDatabase.CreateAsset(fa, path);
            fa.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            foreach (var tex in fa.atlasTextures)
            {
                tex.name = name + " Atlas";
                AssetDatabase.AddObjectToAsset(tex, fa);
            }
            fa.TryAddCharacters(Charset);
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            return fa;
        }

        static Material EnsureMaterial(TMP_FontAsset font, string name, System.Action<Material> init)
        {
            string path = $"{Fonts}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(font.material) { name = name };
            init(m);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static void Outline(Material m, float width, Color color, bool shadow)
        {
            if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", width);
            if (m.HasProperty("_OutlineColor")) m.SetColor("_OutlineColor", color);
            if (width > 0f) m.EnableKeyword("OUTLINE_ON"); else m.DisableKeyword("OUTLINE_ON");
            if (shadow && m.HasProperty("_UnderlayColor"))
            {
                m.EnableKeyword("UNDERLAY_ON");
                m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.75f));
                m.SetFloat("_UnderlayOffsetX", 0.4f);
                m.SetFloat("_UnderlayOffsetY", -0.4f);
                m.SetFloat("_UnderlaySoftness", 0.5f);
            }
            else m.DisableKeyword("UNDERLAY_ON");
        }

        static Material EnsurePaperMaterial()
        {
            string path = "Assets/_Project/Materials/M_Paper.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("Custom/UnlitColor"));
            m.SetColor("_Color", Paper);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
