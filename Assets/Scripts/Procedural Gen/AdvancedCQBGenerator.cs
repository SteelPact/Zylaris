using System.Collections.Generic;
using UnityEngine;

public class AdvancedCQBGenerator : MonoBehaviour
{
    public enum CellType { Empty, Floor, InteriorWall, ExteriorWall, Door, Window }

    [Header("Grid & Scale")]
    public float gridSize = 4f;
    public Vector2Int mapDimensions = new Vector2Int(12, 12); // e.g., 48x48 meters

    [Header("BSP Room Generation Rules")]
    [Tooltip("The smallest a room can be in grid units (e.g., 2 = 8x8 meters)")]
    public int minRoomSize = 2;
    [Tooltip("Chance to spawn a window instead of a solid wall on the outer shell")]
    [Range(0f, 1f)] public float exteriorWindowChance = 0.3f;
    
    [Header("Modular Prefabs")]
    public GameObject floorPrefab;
    public GameObject solidWallPrefab;
    public GameObject doorWallPrefab;
    public GameObject windowWallPrefab;
    public GameObject pillarPrefab; // For corners/seams

    private CellType[,] mapGrid;
    private List<RectInt> rooms;
    private GameObject environmentContainer;

    [ContextMenu("1. Generate Blueprint (Data Only)")]
    public void GenerateBlueprint()
    {
        mapGrid = new CellType[mapDimensions.x, mapDimensions.y];
        rooms = new List<RectInt>();

        // Step 1: Start with the whole map as one giant room
        RectInt initialSpace = new RectInt(0, 0, mapDimensions.x, mapDimensions.y);
        
        // Step 2: Slice it up recursively
        PartitionSpace(initialSpace);

        // Step 3: Carve out the physical properties (Walls, Doors, Windows) into the 2D array
        ProcessGridData();
    }

    [ContextMenu("2. Build 3D Map")]
    public void Build3DMap()
    {
        if (mapGrid == null) GenerateBlueprint();

        if (environmentContainer != null) DestroyImmediate(environmentContainer);
        environmentContainer = new GameObject("CQB_Environment");
        environmentContainer.transform.position = transform.position;

        for (int x = 0; x < mapDimensions.x; x++)
        {
            for (int y = 0; y < mapDimensions.y; y++)
            {
                Vector3 tileCenter = new Vector3(x * gridSize, 0, y * gridSize) + environmentContainer.transform.position;
                
                // Spawn Floors everywhere within the footprint
                SpawnPrefab(floorPrefab, tileCenter, Quaternion.identity);

                // Analyze the cell to place walls properly on the edges
                PlaceWallsForCell(x, y, tileCenter);
            }
        }
    }

    [ContextMenu("Clear Map")]
    public void ClearMap()
    {
        if (environmentContainer != null) DestroyImmediate(environmentContainer);
        mapGrid = null;
    }

    // --- ALGORITHM LOGIC ---

    private void PartitionSpace(RectInt space)
    {
        // Randomly decide to split horizontally or vertically
        bool splitHorizontally = Random.value > 0.5f;

        // Force a split direction if the room is getting too long and narrow
        if (space.width > space.height * 1.5f) splitHorizontally = false;
        else if (space.height > space.width * 1.5f) splitHorizontally = true;

        int maxSplit = (splitHorizontally ? space.height : space.width) - minRoomSize;
        
        if (maxSplit <= minRoomSize)
        {
            // Room is too small to split further, finalize it
            rooms.Add(space);
            return;
        }

        // Calculate the slice
        int splitPoint = Random.Range(minRoomSize, maxSplit);

        RectInt space1, space2;
        if (splitHorizontally)
        {
            space1 = new RectInt(space.x, space.y, space.width, splitPoint);
            space2 = new RectInt(space.x, space.y + splitPoint, space.width, space.height - splitPoint);
        }
        else
        {
            space1 = new RectInt(space.x, space.y, splitPoint, space.height);
            space2 = new RectInt(space.x + splitPoint, space.y, space.width - splitPoint, space.height);
        }

        // Recursively split the new spaces
        PartitionSpace(space1);
        PartitionSpace(space2);
    }

    private void ProcessGridData()
    {
        // 1. Mark everything as floor initially
        for (int x = 0; x < mapDimensions.x; x++)
            for (int y = 0; y < mapDimensions.y; y++)
                mapGrid[x, y] = CellType.Floor;

        // 2. We don't mark walls directly in the grid cells because walls sit BETWEEN grid cells.
        // The data structure here focuses on room bounding. The 3D builder handles the edges.
    }

    private void PlaceWallsForCell(int x, int y, Vector3 tileCenter)
    {
        // Check North (y + 1)
        if (y == mapDimensions.y - 1) 
            SpawnWallType(tileCenter, 0, true); // Exterior
        else if (IsRoomBoundary(x, y, x, y + 1)) 
            SpawnWallType(tileCenter, 0, false); // Interior

        // Check East (x + 1)
        if (x == mapDimensions.x - 1) 
            SpawnWallType(tileCenter, 90, true);
        else if (IsRoomBoundary(x, y, x + 1, y)) 
            SpawnWallType(tileCenter, 90, false);

        // Check South (y - 1)
        if (y == 0) 
            SpawnWallType(tileCenter, 180, true);

        // Check West (x - 1)
        if (x == 0) 
            SpawnWallType(tileCenter, 270, true);
        
        // Spawn pillars at corners to hide seams
        SpawnPrefab(pillarPrefab, tileCenter + new Vector3(-gridSize/2, 0, -gridSize/2), Quaternion.identity);
    }

    private bool IsRoomBoundary(int x1, int y1, int x2, int y2)
    {
        // If two adjacent tiles belong to different rooms, there is a wall between them
        RectInt room1 = GetRoomAt(x1, y1);
        RectInt room2 = GetRoomAt(x2, y2);
        return !room1.Equals(room2);
    }

    private RectInt GetRoomAt(int x, int y)
    {
        foreach (var room in rooms)
        {
            if (x >= room.x && x < room.x + room.width && y >= room.y && y < room.y + room.height)
                return room;
        }
        return new RectInt(); // Fallback
    }

    private void SpawnWallType(Vector3 center, float yRotation, bool isExterior)
    {
        Vector3 offset = Vector3.zero;
        if (yRotation == 0) offset = new Vector3(0, 0, gridSize / 2f);
        if (yRotation == 90) offset = new Vector3(gridSize / 2f, 0, 0);
        if (yRotation == 180) offset = new Vector3(0, 0, -gridSize / 2f);
        if (yRotation == 270) offset = new Vector3(-gridSize / 2f, 0, 0);

        GameObject prefabToSpawn = solidWallPrefab;

        if (isExterior)
        {
            if (Random.value < exteriorWindowChance) prefabToSpawn = windowWallPrefab;
        }
        else
        {
            // Add door logic for interior walls (simplified chance for now)
            if (Random.value < 0.25f) prefabToSpawn = doorWallPrefab;
        }

        SpawnPrefab(prefabToSpawn, center + offset, Quaternion.Euler(0, yRotation, 0));
    }

    private void SpawnPrefab(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return;
        Instantiate(prefab, position, rotation, environmentContainer.transform);
    }

    // --- VISUALIZE DATA BEFORE BUILDING ---
    private void OnDrawGizmos()
    {
        if (rooms == null) return;

        foreach (var room in rooms)
        {
            // Assign a random color to each room to easily see the algorithm's cuts
            Random.InitState(room.x + room.y * 100); 
            Gizmos.color = new Color(Random.value, Random.value, Random.value, 0.5f);
            
            Vector3 center = transform.position + new Vector3(room.x * gridSize + (room.width * gridSize) / 2f, 1f, room.y * gridSize + (room.height * gridSize) / 2f);
            Vector3 size = new Vector3(room.width * gridSize, 2f, room.height * gridSize);
            
            // Shrink the gizmo slightly to show wall boundaries
            Gizmos.DrawCube(center, size * 0.95f);
        }
    }
}