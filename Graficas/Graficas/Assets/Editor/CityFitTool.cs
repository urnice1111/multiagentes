using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Ventana: Tools > Atiza York > Ajustar modelos
/// Ajusta los objetos seleccionados a la escala de la ciudad (1 cuadro = 1 unidad ≈ 5 m):
/// los centra sobre su raíz, los apoya en el piso y los escala de forma uniforme
/// para que quepan en un lote o midan una altura / largo dado.
/// Todo se puede deshacer con Ctrl+Z.
/// </summary>
public class CityFitTool : EditorWindow
{
    // Lotes de edificio según el mapa de Mesa: número, columnas y filas (rectángulo que lo contiene)
    static readonly int[,] Lots =
    {
        {1, 1, 3, 1, 7}, {2, 12, 25, 1, 10}, {3, 35, 38, 1, 10}, {4, 22, 25, 8, 10},
        {5, 12, 13, 10, 10}, {6, 12, 13, 14, 17}, {7, 17, 18, 14, 17}, {8, 22, 25, 14, 17},
        {9, 35, 38, 15, 16}, {10, 1, 3, 16, 18}, {11, 1, 4, 22, 54}, {12, 35, 38, 23, 43},
        {13, 12, 13, 24, 27}, {14, 17, 18, 24, 27}, {15, 22, 25, 24, 29}, {16, 12, 18, 31, 43},
        {17, 22, 25, 33, 35}, {18, 17, 18, 39, 43}, {19, 22, 25, 39, 43}, {20, 12, 18, 48, 51},
        {21, 35, 38, 48, 54}, {22, 22, 25, 52, 54},
    };
    static readonly HashSet<int> LShaped = new HashSet<int> { 2, 11, 16 };

    int lotIndex = 7;            // lote 8 por defecto
    bool customArea = false;
    int colMin = 22, colMax = 25, rowMin = 14, rowMax = 17;
    float margin = 0.1f;
    float maxHeight = 0f;
    float targetHeight = 0.35f;  // peatón
    float targetLength = 0.9f;   // auto
    Vector2 scroll;

    [MenuItem("Tools/Atiza York/Ajustar modelos")]
    static void Open() => GetWindow<CityFitTool>("Ajustar modelos");

    void OnSelectionChange() => Repaint();

    void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        var sel = Selection.transforms;
        EditorGUILayout.HelpBox(
            "Selecciona la RAÍZ (objeto vacío) que contiene el modelo. Se mueve y escala el modelo hijo; " +
            "la raíz queda en su lugar con escala 1.\nEscala de la ciudad: 1 cuadro = 1 unidad ≈ 5 m · " +
            "peatón 0.35 de alto · auto 0.9 de largo · un piso ≈ 0.6.", MessageType.Info);

        if (sel.Length == 0) { EditorGUILayout.LabelField("Nada seleccionado."); EditorGUILayout.EndScrollView(); return; }
        foreach (var t in sel)
        {
            if (TryBounds(t, out Bounds b))
                EditorGUILayout.LabelField(t.name, $"ancho {b.size.x:0.00} · alto {b.size.y:0.00} · fondo {b.size.z:0.00}");
            else EditorGUILayout.LabelField(t.name, "sin mallas");
        }

        GUILayout.Space(8);
        EditorGUILayout.LabelField("Básico", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Centrar y apoyar en el piso")) Apply(sel, "Centrar", t => CenterAndGround(t));
            if (GUILayout.Button("Poner de pie (X -90°)")) Apply(sel, "Poner de pie", t => RotateChildren(t, Quaternion.Euler(-90, 0, 0)));
            if (GUILayout.Button("Girar 90° en Y")) Apply(sel, "Girar", t => RotateChildren(t, Quaternion.Euler(0, 90, 0)));
        }

        GUILayout.Space(8);
        EditorGUILayout.LabelField("Peatones y autos", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            targetHeight = EditorGUILayout.FloatField("Altura", targetHeight);
            if (GUILayout.Button("Escalar a esta altura", GUILayout.Width(170)))
                Apply(sel, "Escalar altura", t => FitScale(t, b => targetHeight / b.size.y));
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            targetLength = EditorGUILayout.FloatField("Largo", targetLength);
            if (GUILayout.Button("Escalar a este largo", GUILayout.Width(170)))
                Apply(sel, "Escalar largo", t => FitScale(t, b => targetLength / Mathf.Max(b.size.x, b.size.z)));
        }

        GUILayout.Space(8);
        EditorGUILayout.LabelField("Edificios: colocar en un lote", EditorStyles.boldLabel);
        customArea = EditorGUILayout.Toggle("Área personalizada", customArea);
        if (!customArea)
        {
            var names = new string[Lots.GetLength(0)];
            for (int i = 0; i < names.Length; i++)
                names[i] = $"Lote {Lots[i, 0]}  ({Lots[i, 2] - Lots[i, 1] + 1}x{Lots[i, 4] - Lots[i, 3] + 1}){(LShaped.Contains(Lots[i, 0]) ? "  forma L" : "")}";
            lotIndex = EditorGUILayout.Popup("Lote", lotIndex, names);
            colMin = Lots[lotIndex, 1]; colMax = Lots[lotIndex, 2]; rowMin = Lots[lotIndex, 3]; rowMax = Lots[lotIndex, 4];
            if (LShaped.Contains(Lots[lotIndex, 0]))
                EditorGUILayout.HelpBox("Este lote tiene forma de L: usa 'Área personalizada' con la parte rectangular donde va cada modelo.", MessageType.Warning);
        }
        else
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                colMin = EditorGUILayout.IntField("Columnas de", colMin); colMax = EditorGUILayout.IntField("a", colMax);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                rowMin = EditorGUILayout.IntField("Filas de", rowMin); rowMax = EditorGUILayout.IntField("a", rowMax);
            }
        }
        margin = EditorGUILayout.FloatField("Margen", margin);
        maxHeight = EditorGUILayout.FloatField("Altura máx. (0 = sin límite)", maxHeight);
        float w = colMax - colMin + 1, d = rowMax - rowMin + 1;
        Vector3 center = new Vector3((colMin - 1 + colMax) * 0.5f, 0f, (109 - rowMin - rowMax) * 0.5f);
        EditorGUILayout.LabelField("Centro en Unity", $"({center.x:0.##}, 0, {center.z:0.##}) · espacio {w}x{d}");

        if (GUILayout.Button("Mover al lote y ajustar tamaño", GUILayout.Height(28)))
            Apply(sel, "Ajustar a lote", t =>
            {
                t.position = center;
                FitScale(t, b =>
                {
                    float f = Mathf.Min((w - margin) / b.size.x, (d - margin) / b.size.z);
                    if (maxHeight > 0f) f = Mathf.Min(f, maxHeight / b.size.y);
                    return f;
                });
            });
        EditorGUILayout.EndScrollView();
    }

    // ---------- operaciones ----------

    static void Apply(Transform[] sel, string undo, System.Action<Transform> op)
    {
        foreach (var t in sel)
        {
            Undo.RegisterFullObjectHierarchyUndo(t.gameObject, undo);
            op(t);
            EditorUtility.SetDirty(t.gameObject);
        }
    }

    static bool TryBounds(Transform root, out Bounds bounds)
    {
        bounds = default;
        bool any = false;
        foreach (var r in root.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            Bounds rb = r.bounds;
            if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
            {
                // en modo edición el bounds del skinned puede no estar actualizado
                smr.updateWhenOffscreen = false;
                rb = smr.bounds;
            }
            if (!any) { bounds = rb; any = true; } else bounds.Encapsulate(rb);
        }
        return any;
    }

    /// <summary>Mueve los hijos para que el modelo quede centrado sobre la raíz y apoyado en su altura.</summary>
    static void CenterAndGround(Transform root)
    {
        if (!TryBounds(root, out Bounds b)) return;
        Vector3 offset = new Vector3(root.position.x - b.center.x, root.position.y - b.min.y, root.position.z - b.center.z);
        foreach (Transform child in root) child.position += offset;
    }

    static void RotateChildren(Transform root, Quaternion rot)
    {
        foreach (Transform child in root)
        {
            child.rotation = root.rotation * rot * Quaternion.Inverse(root.rotation) * child.rotation;
            child.position = root.position + root.rotation * rot * Quaternion.Inverse(root.rotation) * (child.position - root.position);
        }
        CenterAndGround(root);
    }

    static void FitScale(Transform root, System.Func<Bounds, float> factorFor)
    {
        if (!TryBounds(root, out Bounds b)) return;
        float f = factorFor(b);
        if (float.IsNaN(f) || float.IsInfinity(f) || f <= 0f) return;
        foreach (Transform child in root)
        {
            child.localScale *= f;
            child.position = root.position + (child.position - root.position) * f;
        }
        CenterAndGround(root);
    }
}
