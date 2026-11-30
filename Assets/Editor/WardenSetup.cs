// One-off batch-mode setup: rebuild the shore NavMesh, assign WardenBrain to the warden and save
// the scene. Deleted after it has run once.
using System;
using System.Linq;
using System.Reflection;
using Unity.AI.Navigation;
using Unity.Behavior;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

public static class WardenSetup
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string GraphPath = "Assets/Scripts/AI/WardenBrain.asset";
    private const string NavMeshPath = "Assets/Scenes/SampleScene/NavMesh-NavMesh Surface.asset";

    public static void Run()
    {
        try
        {
            Setup();
            Debug.Log("[WardenSetup] SUCCESS");
            EditorApplication.Exit(0);
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[WardenSetup] FAILED: " + exception);
            EditorApplication.Exit(1);
        }
    }

    private static void Setup()
    {
        AssetDatabase.ImportAsset(GraphPath,
            ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(GraphPath);
        Debug.Log("[WardenSetup] Assets in graph file: " +
                  string.Join(", ", assets.Select(a => a == null ? "null" : a.GetType().Name)));

        BehaviorGraph graph = assets.OfType<BehaviorGraph>().FirstOrDefault();
        PropertyInfo rootProperty = typeof(BehaviorGraph).GetProperty("RootGraph",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        object rootGraph = graph != null && rootProperty != null ? rootProperty.GetValue(graph) : null;
        object rootNode = rootGraph?.GetType()
            .GetField("Root", BindingFlags.Instance | BindingFlags.Public)?.GetValue(rootGraph);

        // A first import can defer the behaviour rebuild; force it through the authoring asset.
        if (graph == null || rootNode == null)
        {
            Debug.Log("[WardenSetup] Runtime graph missing or empty, forcing a rebuild.");
            Type authoringType = Type.GetType("Unity.Behavior.BehaviorAuthoringGraph, Unity.Behavior.Authoring");
            object authoring = authoringType == null
                ? null
                : assets.FirstOrDefault(a => a != null && authoringType.IsInstanceOfType(a));

            if (authoring == null)
                throw new System.Exception("Could not load the Behaviour authoring graph for " + GraphPath);

            MethodInfo rebuild = authoringType.GetMethod("RebuildGraphAndBlackboardRuntimeData",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

            if (rebuild == null)
                throw new System.Exception("The Behaviour package has no runtime rebuild entry point.");

            rebuild.Invoke(authoring, null);
            EditorUtility.SetDirty((UnityEngine.Object)authoring);
            AssetDatabase.SaveAssets();

            assets = AssetDatabase.LoadAllAssetsAtPath(GraphPath);
            graph = assets.OfType<BehaviorGraph>().FirstOrDefault();
            rootGraph = graph != null ? rootProperty?.GetValue(graph) : null;
            rootNode = rootGraph?.GetType()
                .GetField("Root", BindingFlags.Instance | BindingFlags.Public)?.GetValue(rootGraph);
        }

        Debug.Log("[WardenSetup] Runtime root node: " +
                  (rootNode != null ? rootNode.GetType().FullName : "NULL"));

        if (graph == null || rootNode == null)
            throw new System.Exception("The runtime graph has no root node; WardenBrain did not build.");

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        GameObject warden = GameObject.Find("Lake Warden");
        if (warden == null) throw new System.Exception("Lake Warden is missing from the scene.");

        BehaviorGraphAgent agent = warden.GetComponent<BehaviorGraphAgent>();
        if (agent == null) throw new System.Exception("Lake Warden has no BehaviorGraphAgent.");

        agent.Graph = graph;
        EditorUtility.SetDirty(agent);

        NavMeshSurface surface = UnityEngine.Object.FindAnyObjectByType<NavMeshSurface>();
        if (surface == null) throw new System.Exception("The scene has no NavMeshSurface.");

        surface.collectObjects = CollectObjects.Volume;
        surface.center = new Vector3(460f, 28f, 657.5f);
        surface.size = new Vector3(130f, 14f, 95f);
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.3f;
        surface.minRegionArea = 2f;
        surface.BuildNavMesh();

        NavMeshData data = surface.navMeshData;
        if (data == null) throw new System.Exception("The shore NavMesh bake produced no data.");

        if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null)
            AssetDatabase.DeleteAsset(NavMeshPath);

        AssetDatabase.CreateAsset(data, NavMeshPath);
        surface.navMeshData = data;
        EditorUtility.SetDirty(surface);
        AssetDatabase.SaveAssets();

        bool sampled = NavMesh.SamplePosition(new Vector3(455f, 24f, 640f), out NavMeshHit hit,
            16f, NavMesh.AllAreas);
        Debug.Log("[WardenSetup] Shore sample: " + sampled + " at " + hit.position +
                  " (water level 20.6)");

        if (!sampled) throw new System.Exception("No NavMesh was found on the south shore.");

        warden.transform.position = hit.position + Vector3.up * 0.02f;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }
}
