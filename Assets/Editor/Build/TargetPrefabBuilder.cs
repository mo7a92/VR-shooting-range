using UnityEditor;
using UnityEngine;
using VRRange.Core;
using VRRange.Targets;

namespace VRRange.Editor
{
    /// <summary>
    /// Lane target prefab: hanger + pop-up pivot + four face variants (0.5.0) under the pivot, one shown at a time by
    /// <see cref="BullseyeTarget.SetType"/>: the paper bullseye on its wooden backer, an IPSC-style cardboard silhouette on a
    /// stick, a white-painted steel plate hanging on chains (swings when hit), and a small precision bullseye.
    /// </summary>
    public static class TargetPrefabBuilder
    {
        public const float FaceSize = 0.6f;
        public const float FaceHeight = 1.5f;   // centre of the face above the floor
        public const float RailHeight = 3.0f;
        /// <summary>Height of the pop-up hinge (top of the hanging target).</summary>
        public const float PivotHeight = FaceHeight + FaceSize * 0.5f + 0.05f;

        public static GameObject Target { get; private set; }

        public static void Build()
        {
            SetupLog.Section("Target prefab");
            var root = new GameObject("Target_Bullseye");
            int targetLayer = EditorRefs.Layer("Target");
            var metal = MaterialLibrary.Pbr("metal_brushed", "RailMetal", 2f);
            var gunmetal = MaterialLibrary.Pbr("gunmetal", "TrolleyMetal", 4f);

            // Hanger from the ceiling rail down to the pop-up hinge (the carrier sits on the rail).
            EditorRefs.MeshObject(root, "Hanger", EditorMeshUtil.Box("TargetHanger", new Vector3(0.03f, RailHeight - PivotHeight, 0.03f), 2f),
                new[] { metal }, new Vector3(0f, (RailHeight + PivotHeight) * 0.5f, 0f), default, targetLayer);
            EditorRefs.MeshObject(root, "Trolley", EditorMeshUtil.Box("TargetTrolley", new Vector3(0.14f, 0.08f, 0.2f), 2f),
                new[] { gunmetal }, new Vector3(0f, RailHeight - 0.08f, 0f), default, targetLayer);

            // Pop-up pivot at the top so the target folds back and down when hidden; a cross bar carries every face.
            var pivot = EditorRefs.Child(root, "PopUpPivot", new Vector3(0f, PivotHeight, 0f));
            EditorRefs.MeshObject(pivot, "CrossBar", EditorMeshUtil.Box("TargetCrossBar", new Vector3(0.5f, 0.025f, 0.025f), 2f), new[] { gunmetal }, new Vector3(0f, 0.0f, 0.02f), default, targetLayer);

            // --- paper bullseye (the original face) ---
            var bull = EditorRefs.Child(pivot, "Bullseye");
            var frame = EditorRefs.MeshObject(bull, "Frame", EditorMeshUtil.Box("TargetFrame", new Vector3(FaceSize + 0.06f, FaceSize + 0.1f, 0.025f), 2f),
                new[] { MaterialLibrary.Flat("TargetBacking", new Color(0.55f, 0.45f, 0.33f), 0.2f) }, new Vector3(0f, -(FaceSize * 0.5f + 0.05f), 0.02f), default, targetLayer);
            frame.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Wood;
            var frameCol = frame.AddComponent<BoxCollider>(); frameCol.size = new Vector3(FaceSize + 0.06f, FaceSize + 0.1f, 0.025f);
            var faceTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{RangePaths.ArtTextures}/target_face_albedo.png");
            var faceMat = MaterialLibrary.UnlitTexture("TargetFace", faceTex, false, true);
            var face = EditorRefs.MeshObject(bull, "Face", EditorMeshUtil.Quad("TargetFace", FaceSize, FaceSize), new[] { faceMat }, new Vector3(0f, -(FaceSize * 0.5f + 0.05f), 0f), default, targetLayer);
            face.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Paper;
            var faceCol = face.AddComponent<BoxCollider>(); faceCol.size = new Vector3(FaceSize, FaceSize, 0.01f); faceCol.center = new Vector3(0f, 0f, 0.004f);

            // --- cardboard silhouette on a wooden stick (zones: TargetScoring) ---
            var sil = EditorRefs.Child(pivot, "Silhouette");
            const float silW = 0.46f, silH = 0.76f;
            float silCentre = -(silH * 0.5f + 0.03f);
            var silTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{RangePaths.ArtTextures}/target_silhouette_albedo.png");
            var silMat = MaterialLibrary.UnlitTexture("TargetSilhouette", silTex, false, true);
            silMat.SetFloat("_AlphaClip", 1f); silMat.SetFloat("_Cutoff", 0.5f); silMat.EnableKeyword("_ALPHATEST_ON"); silMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest; silMat.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(silMat);
            EditorRefs.MeshObject(sil, "Stick", EditorMeshUtil.Box("TargetStick", new Vector3(0.04f, silH + 0.06f, 0.018f), 2f),
                new[] { MaterialLibrary.Flat("TargetBacking", new Color(0.55f, 0.45f, 0.33f), 0.2f) }, new Vector3(0f, silCentre + 0.03f, 0.02f), default, targetLayer);
            var silFace = EditorRefs.MeshObject(sil, "Face", EditorMeshUtil.Quad("TargetSilhouetteFace", silW, silH), new[] { silMat }, new Vector3(0f, silCentre, 0f), default, targetLayer);
            silFace.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Paper;
            // colliders follow the cardboard: torso (rounded corners are scored as misses), neck, head
            AddBox(silFace, new Vector2(0f, (TargetScoring.SilTorso.yMin + TargetScoring.SilTorso.yMax) * 0.5f), TargetScoring.SilTorso.size);
            AddBox(silFace, TargetScoring.SilNeck.center, TargetScoring.SilNeck.size);
            AddBox(silFace, TargetScoring.SilHeadCentre, Vector2.one * TargetScoring.SilHeadRadius * 2f);

            // --- steel plate on two chains (swings back when hit) ---
            var steel = EditorRefs.Child(pivot, "Steel");
            const float chain = 0.13f, r = TargetScoring.SteelRadius;
            var plateMat = MaterialLibrary.UnlitTexture("TargetSteelPlate", AssetDatabase.LoadAssetAtPath<Texture2D>($"{RangePaths.ArtTextures}/target_plate_albedo.png"), false, true);
            plateMat.SetFloat("_Smoothness", 0.42f); plateMat.SetFloat("_Metallic", 0.15f); EditorUtility.SetDirty(plateMat);
            var plateEdge = gunmetal;
            var swingPivot = EditorRefs.Child(steel, "SwingPivot", new Vector3(0f, -0.02f, 0f));
            foreach (var sx in new[] { -1f, 1f })
                EditorRefs.MeshObject(swingPivot, sx < 0 ? "ChainL" : "ChainR", EditorMeshUtil.Cylinder("TargetChain", 0.004f, chain, 6, false), new[] { gunmetal }, new Vector3(sx * r * 0.55f, -chain * 0.5f, 0f), default, targetLayer);
            float plateY = -chain - r + 0.01f;
            var plate = EditorRefs.MeshObject(swingPivot, "Face", EditorMeshUtil.Disc("TargetSteelDisc", r, 48), new[] { plateMat }, new Vector3(0f, plateY, -0.0085f), default, targetLayer);
            plate.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Metal;
            var plateCol = plate.AddComponent<BoxCollider>(); plateCol.size = new Vector3(r * 2f, r * 2f, 0.012f); plateCol.center = new Vector3(0f, 0f, 0.006f);
            EditorRefs.MeshObject(swingPivot, "PlateRim", EditorMeshUtil.Cylinder("TargetSteelRim", r, 0.012f, 48, true), new[] { plateEdge }, new Vector3(0f, plateY, 0f), default, targetLayer);
            var swing = swingPivot.AddComponent<SteelPlateSwing>();

            // --- small precision bullseye on a slim backer ---
            var prec = EditorRefs.Child(pivot, "Precision");
            const float ps = TargetScoring.PrecisionSize;
            float precCentre = -(0.15f + ps * 0.5f + 0.04f);
            EditorRefs.MeshObject(prec, "Rod", EditorMeshUtil.Box("TargetPrecisionRod", new Vector3(0.02f, 0.17f, 0.02f), 2f), new[] { gunmetal }, new Vector3(0f, -0.085f, 0.02f), default, targetLayer);
            var precFrame = EditorRefs.MeshObject(prec, "Frame", EditorMeshUtil.Box("TargetPrecisionFrame", new Vector3(ps + 0.05f, ps + 0.05f, 0.02f), 2f),
                new[] { MaterialLibrary.Flat("TargetBacking", new Color(0.55f, 0.45f, 0.33f), 0.2f) }, new Vector3(0f, precCentre, 0.017f), default, targetLayer);
            precFrame.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Wood;
            precFrame.AddComponent<BoxCollider>().size = new Vector3(ps + 0.05f, ps + 0.05f, 0.02f);
            var precFace = EditorRefs.MeshObject(prec, "Face", EditorMeshUtil.Quad("TargetPrecisionFace", ps, ps), new[] { faceMat }, new Vector3(0f, precCentre, 0f), default, targetLayer);
            precFace.AddComponent<SurfaceMaterialTag>().surface = SurfaceType.Paper;
            var precCol = precFace.AddComponent<BoxCollider>(); precCol.size = new Vector3(ps, ps, 0.01f); precCol.center = new Vector3(0f, 0f, 0.004f);

            var target = root.AddComponent<BullseyeTarget>();
            target.Initialize(SettingsAssetBuilder.Rules, face.transform, FxPrefabBuilder.ImpactMarker);
            target.SetVariants(new[]
            {
                new BullseyeTarget.FaceVariant { type = TargetType.Bullseye, root = bull, face = face.transform },
                new BullseyeTarget.FaceVariant { type = TargetType.Silhouette, root = sil, face = silFace.transform },
                new BullseyeTarget.FaceVariant { type = TargetType.Steel, root = steel, face = plate.transform },
                new BullseyeTarget.FaceVariant { type = TargetType.Precision, root = prec, face = precFace.transform },
            }, swing);
            sil.SetActive(false); steel.SetActive(false); prec.SetActive(false);

            var path = $"{RangePaths.Prefabs}/Target_Bullseye.prefab";
            Target = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            SetupLog.Ok("Target prefab built (bullseye, silhouette, steel plate, precision)");
        }

        static void AddBox(GameObject go, Vector2 centre, Vector2 size)
        {
            var c = go.AddComponent<BoxCollider>(); c.center = new Vector3(centre.x, centre.y, 0.004f); c.size = new Vector3(size.x, size.y, 0.01f);
        }
    }
}
