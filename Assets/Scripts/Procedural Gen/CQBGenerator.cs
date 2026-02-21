using System.Collections.Generic;
using UnityEngine;

public class CQBGenerator : MonoBehaviour
{
    [Header("Grid Settings")]
    [Tooltip("Standard FPS grid size is 4 meters.")]
    public float gridSize = 4f;

    [System.Serializable]
    public class PrefabLibrary
    {
        public GameObject floorPrefab;
        public GameObject solidWallPrefab;
        public GameObject doorwayWallPrefab;
        public GameObject windowWallPrefab;
    }

    [Header("Modular Prefabs")]
    public PrefabLibrary prefabs;

    [System.Serializable]
    public struct BuildingZone
    {
        public string zoneName;
        public Vector3 centerPosition;
        [Tooltip("Size in GRID UNITS (e.g., 5x5 units = 20x20 meters)")]
        public Vector2Int sizeInGridUnits;
    }

    [Header("Generation Zones")]
    public List<BuildingZone> buildingZones = new List<BuildingZone>();

    // Hidden list to track spawned objects so we can delete them when regenerating
    private List<GameObject> generatedObjects = new List<GameObject>();

    [ContextMenu("Generate Buildings")]
    public void GenerateAllBuildings()
    {
        ClearMap();

        if (buildingZones.Count == 0)
        {
            Debug.LogWarning("No building zones defined!");
            return;
        }

        foreach (var zone in buildingZones)
        {
            GenerateBuilding(zone);
        }
    }

    [ContextMenu("Clear Map")]
    public void ClearMap()
    {
        foreach (var obj in generatedObjects)
        {
            if (obj != null) DestroyImmediate(obj);
        }
        generatedObjects.Clear();
    }

    private void GenerateBuilding(BuildingZone zone)
    {
        // Create a parent object for this specific building to keep the hierarchy clean
        GameObject buildingParent = new GameObject($"Building_{zone.zoneName}");
        buildingParent.transform.position = zone.centerPosition;
        generatedObjects.Add(buildingParent);

        int width = zone.sizeInGridUnits.x;
        int depth = zone.sizeInGridUnits.y;

        // Calculate the bottom-left starting corner based on the center position
        Vector3 startCorner = zone.centerPosition - new Vector3((width * gridSize) / 2f, 0, (depth * gridSize) / 2f);

        // 1. GENERATE FLOORS
        for (int x = 0; x < width; x++)
        {
            for (int z = 0; z < depth; z++)
            {
                Vector3 tilePos = startCorner + new Vector3(x * gridSize + (gridSize / 2f), 0, z * gridSize + (gridSize / 2f));
                SpawnPrefab(prefabs.floorPrefab, tilePos, Quaternion.identity, buildingParent.transform);

                // 2. GENERATE OUTER SHELL (Perimeter Walls)
                if (z == depth - 1) // North Outer Edge
                    SpawnWall(tilePos, 0, prefabs.solidWallPrefab, buildingParent.transform);
                if (x == width - 1) // East Outer Edge
                    SpawnWall(tilePos, 90, prefabs.solidWallPrefab, buildingParent.transform);
                if (z == 0)         // South Outer Edge (Let's make a front door here)
                {
                    GameObject wallType = (x == width / 2) ? prefabs.doorwayWallPrefab : prefabs.solidWallPrefab;
                    SpawnWall(tilePos, 180, wallType, buildingParent.transform);
                }
                if (x == 0)         // West Outer Edge
                    SpawnWall(tilePos, 270, prefabs.solidWallPrefab, buildingParent.transform);

                // 3. GENERATE INTERIOR LAYOUT (Simplified BSP / Room Splitting)
                // Avoid placing interior walls on the very edges
                if (x > 0 && x < width - 1 && z > 0 && z < depth - 1)
                {
                    // Split the building down the middle horizontally
                    if (z == depth / 2)
                    {
                        // Ensure at least one door to pass through the splitting wall
                        GameObject interiorWallType = (x == width / 2) ? prefabs.doorwayWallPrefab : prefabs.solidWallPrefab;
                        SpawnWall(tilePos, 0, interiorWallType, buildingParent.transform);
                    }
                    
                    // Split one of the halves vertically to make a smaller room
                    if (x == width / 2 && z < depth / 2) 
                    {
                        GameObject interiorWallType = (z == depth / 4) ? prefabs.doorwayWallPrefab : prefabs.solidWallPrefab;
                        SpawnWall(tilePos, 90, interiorWallType, buildingParent.transform);
                    }
                }
            }
        }
    }

    private void SpawnWall(Vector3 tileCenter, float yRotation, GameObject prefab, Transform parent)
    {
        if (prefab == null) return;

        // Move the wall from the center of the tile to the edge based on its rotation
        Vector3 offset = Vector3.zero;
        if (yRotation == 0) offset = new Vector3(0, 0, gridSize / 2f);       // North Edge
        if (yRotation == 90) offset = new Vector3(gridSize / 2f, 0, 0);      // East Edge
        if (yRotation == 180) offset = new Vector3(0, 0, -gridSize / 2f);    // South Edge
        if (yRotation == 270) offset = new Vector3(-gridSize / 2f, 0, 0);    // West Edge

        SpawnPrefab(prefab, tileCenter + offset, Quaternion.Euler(0, yRotation, 0), parent);
    }

    private void SpawnPrefab(GameObject prefab, Vector3 position, Quaternion rotation, Transform parent)
    {
        if (prefab == null) return;
        GameObject newObj = Instantiate(prefab, position, rotation, parent);
    }

    // DRAW DEBUG BOXES IN THE SCENE VIEW
    private void OnDrawGizmos()
    {
        if (buildingZones == null || buildingZones.Count == 0) return;

        foreach (var zone in buildingZones)
        {
            Gizmos.color = new Color(0, 1, 0, 0.3f); // Semi-transparent green
            
            // Calculate actual physical size based on grid units
            Vector3 physicalSize = new Vector3(zone.sizeInGridUnits.x * gridSize, 3f, zone.sizeInGridUnits.y * gridSize);
            
            // Draw a solid cube and a wire cube for better visibility
            Gizmos.DrawCube(zone.centerPosition + Vector3.up * 1.5f, physicalSize); // Offset Y by 1.5 to sit on the ground
            
            Gizmos.color = Color.green;
            Gizmos.DrawWireCube(zone.centerPosition + Vector3.up * 1.5f, physicalSize);
        }
    }
}