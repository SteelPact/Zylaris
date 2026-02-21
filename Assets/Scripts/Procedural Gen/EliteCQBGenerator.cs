using System.Collections.Generic;
using UnityEngine;

public class EliteCQBGenerator : MonoBehaviour
{
    // --- HIGHLY CUSTOMIZABLE TOGGLES & WEIGHTS ---
    [Header("Grid & Dimensions")]
    public float gridSize = 4f;
    public Vector2Int mapDimensions = new Vector2Int(12, 12);
    [Tooltip("Number of stories the building will have.")]
     public int numberOfFloors = 1;
    [Tooltip("Height of each floor in Unity Units (Meters).")]
    public float floorHeight = 3f;

    [Header("Prefab Offsets (The Sinking Fix)")]
    [Tooltip("If your wall is 3m tall with a center pivot, set this to 1.5")]
    public float wallYOffset = 1.5f;
    [Tooltip("If your floor sinks, add half its thickness here")]
    public float floorYOffset = 0f;

    [Header("BSP Room Generation Toggles")]
    public bool enforceMaxRooms = false;
    public int maxRoomsPerFloor = 10;
    public int minRoomSize = 2;
    [Range(0f, 1f)] public float exteriorWindowChance = 0.3f;

    [Header("Graph Theory / Connectivity")]
    [Tooltip("Ensures every single room is accessible via a primary path.")]
    public bool guaranteeConnectivity = true;
    [Tooltip("Allows rooms to have multiple entrances (flanking routes).")]
    public bool allowLoopingPaths = true;
    [Range(0f, 1f)] public float extraDoorChance = 0.25f;

    [Header("Modular Prefabs")]
    public GameObject floorPrefab;
    public GameObject solidWallPrefab;
    public GameObject doorWallPrefab;
    public GameObject windowWallPrefab;

    // Data Structures
    public class RoomNode
    {
        public RectInt bounds;
        public int floorLevel;
        public List<RoomNode> connectedRooms = new List<RoomNode>();
    }

    private List<RoomNode> allRooms;
    private GameObject environmentContainer;
    private List<Vector3> doorLocations; // Tracks where we've placed doors

    [ContextMenu("Generate Full Building")]
    public void GenerateBuilding()
    {
        ClearMap();
        environmentContainer = new GameObject("CQB_Advanced_Environment");
        environmentContainer.transform.position = transform.position;

        allRooms = new List<RoomNode>();
        doorLocations = new List<Vector3>();

        // Generate floor by floor
        for (int i = 0; i < numberOfFloors; i++)
        {
            GenerateFloorData(i);
        }

        Build3DEnvironment();
    }

    [ContextMenu("Clear Map")]
    public void ClearMap()
    {
        if (environmentContainer != null) DestroyImmediate(environmentContainer);
        if (allRooms != null) allRooms.Clear();
        if (doorLocations != null) doorLocations.Clear();
    }

    // --- 1. DATA GENERATION (LOGIC LAYER) ---
    private void GenerateFloorData(int floorIndex)
    {
        RectInt initialSpace = new RectInt(0, 0, mapDimensions.x, mapDimensions.y);
        List<RoomNode> floorRooms = new List<RoomNode>();
        
        PartitionSpace(initialSpace, floorIndex, floorRooms);

        if (guaranteeConnectivity || allowLoopingPaths)
        {
            CalculateGraphConnectivity(floorRooms, floorIndex);
        }

        allRooms.AddRange(floorRooms);
    }

    private void PartitionSpace(RectInt space, int floorIndex, List<RoomNode> floorRooms)
    {
        // Stop if we hit the toggleable max room limit
        if (enforceMaxRooms && floorRooms.Count >= maxRoomsPerFloor) return;

        bool splitHorizontally = Random.value > 0.5f;
        if (space.width > space.height * 1.5f) splitHorizontally = false;
        else if (space.height > space.width * 1.5f) splitHorizontally = true;

        int maxSplit = (splitHorizontally ? space.height : space.width) - minRoomSize;

        if (maxSplit <= minRoomSize)
        {
            floorRooms.Add(new RoomNode { bounds = space, floorLevel = floorIndex });
            return;
        }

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

        PartitionSpace(space1, floorIndex, floorRooms);
        PartitionSpace(space2, floorIndex, floorRooms);
    }

    // --- 2. GRAPH THEORY (PATHFINDING LAYER) ---
    private void CalculateGraphConnectivity(List<RoomNode> floorRooms, int floorIndex)
    {
        // Simple Minimum Spanning Tree approach for guaranteed connectivity
        List<RoomNode> connectedNetwork = new List<RoomNode>();
        connectedNetwork.Add(floorRooms[0]); // Start with the first room

        while (connectedNetwork.Count < floorRooms.Count)
        {
            bool connectionMade = false;

            foreach (var connectedRoom in connectedNetwork)
            {
                foreach (var isolatedRoom in floorRooms)
                {
                    if (connectedNetwork.Contains(isolatedRoom)) continue;

                    // Check if rooms share a wall
                    if (AreRoomsAdjacent(connectedRoom.bounds, isolatedRoom.bounds, out Vector3 doorPos))
                    {
                        doorPos.y = floorIndex * floorHeight; // Adjust height for the current floor
                        doorLocations.Add(doorPos);
                        
                        connectedRoom.connectedRooms.Add(isolatedRoom);
                        isolatedRoom.connectedRooms.Add(connectedRoom);
                        
                        connectedNetwork.Add(isolatedRoom);
                        connectionMade = true;
                        break; 
                    }
                }
                if (connectionMade) break;
            }

            if (!connectionMade) break; // Failsafe to prevent infinite loops if rooms physically can't connect
        }

        // Add loops/flanks (Multiple entrances)
        if (allowLoopingPaths)
        {
            for (int i = 0; i < floorRooms.Count; i++)
            {
                for (int j = i + 1; j < floorRooms.Count; j++)
                {
                    // If adjacent but not yet connected
                    if (!floorRooms[i].connectedRooms.Contains(floorRooms[j]) && 
                        AreRoomsAdjacent(floorRooms[i].bounds, floorRooms[j].bounds, out Vector3 loopDoorPos))
                    {
                        if (Random.value <= extraDoorChance)
                        {
                            loopDoorPos.y = floorIndex * floorHeight;
                            doorLocations.Add(loopDoorPos);
                            floorRooms[i].connectedRooms.Add(floorRooms[j]);
                            floorRooms[j].connectedRooms.Add(floorRooms[i]);
                        }
                    }
                }
            }
        }
    }

    private bool AreRoomsAdjacent(RectInt r1, RectInt r2, out Vector3 doorPos)
    {
        doorPos = Vector3.zero;
        
        // Share vertical edge
        if (r1.xMax == r2.xMin || r2.xMax == r1.xMin)
        {
            int overlapYMin = Mathf.Max(r1.yMin, r2.yMin);
            int overlapYMax = Mathf.Min(r1.yMax, r2.yMax);
            if (overlapYMax > overlapYMin)
            {
                int sharedX = (r1.xMax == r2.xMin) ? r1.xMax : r2.xMax;
                doorPos = new Vector3(sharedX * gridSize, 0, (overlapYMin + 0.5f) * gridSize);
                return true;
            }
        }
        // Share horizontal edge
        if (r1.yMax == r2.yMin || r2.yMax == r1.yMin)
        {
            int overlapXMin = Mathf.Max(r1.xMin, r2.xMin);
            int overlapXMax = Mathf.Min(r1.xMax, r2.xMax);
            if (overlapXMax > overlapXMin)
            {
                int sharedY = (r1.yMax == r2.yMin) ? r1.yMax : r2.yMax;
                doorPos = new Vector3((overlapXMin + 0.5f) * gridSize, 0, sharedY * gridSize);
                return true;
            }
        }
        return false;
    }

    // --- 3. PHYSICAL GENERATION (SPAWN LAYER) ---
    private void Build3DEnvironment()
    {
        foreach (var room in allRooms)
        {
            float floorBaseY = room.floorLevel * floorHeight;

            for (int x = room.bounds.xMin; x < room.bounds.xMax; x++)
            {
                for (int y = room.bounds.yMin; y < room.bounds.yMax; y++)
                {
                    Vector3 tileCenter = new Vector3(x * gridSize + (gridSize / 2f), floorBaseY, y * gridSize + (gridSize / 2f)) + environmentContainer.transform.position;
                    
                    // Spawn Floor with Y Offset fix
                    SpawnPrefab(floorPrefab, tileCenter + new Vector3(0, floorYOffset, 0), Quaternion.identity);

                    // Spawn Walls
                    if (y == room.bounds.yMax - 1) PlaceWall(tileCenter, 0, floorBaseY, room.bounds.yMax == mapDimensions.y); // North
                    if (x == room.bounds.xMax - 1) PlaceWall(tileCenter, 90, floorBaseY, room.bounds.xMax == mapDimensions.x); // East
                    if (y == room.bounds.yMin) PlaceWall(tileCenter, 180, floorBaseY, room.bounds.yMin == 0); // South
                    if (x == room.bounds.xMin) PlaceWall(tileCenter, 270, floorBaseY, room.bounds.xMin == 0); // West
                }
            }
        }
    }

    private void PlaceWall(Vector3 tileCenter, float yRotation, float floorBaseY, bool isExterior)
    {
        Vector3 offset = Vector3.zero;
        if (yRotation == 0) offset = new Vector3(0, 0, gridSize / 2f);
        if (yRotation == 90) offset = new Vector3(gridSize / 2f, 0, 0);
        if (yRotation == 180) offset = new Vector3(0, 0, -gridSize / 2f);
        if (yRotation == 270) offset = new Vector3(-gridSize / 2f, 0, 0);

        Vector3 wallPos = tileCenter + offset;
        wallPos.y = floorBaseY + wallYOffset; // Fixes the sinking center pivot!

        GameObject prefabToSpawn = solidWallPrefab;

        // Check Graph Theory Data to see if a door belongs here
        bool hasDoor = false;
        foreach (var d in doorLocations)
        {
            // If the wall position matches a door position generated by the graph
            if (Vector3.Distance(new Vector3(wallPos.x, 0, wallPos.z), new Vector3(d.x, 0, d.z)) < 0.5f && Mathf.Abs(d.y - floorBaseY) < 0.1f)
            {
                hasDoor = true;
                break;
            }
        }

        if (hasDoor)
        {
            prefabToSpawn = doorWallPrefab;
        }
        else if (isExterior && Random.value < exteriorWindowChance)
        {
            prefabToSpawn = windowWallPrefab;
        }

        // Avoid spawning duplicate walls on shared interior edges
        Collider[] hitColliders = Physics.OverlapSphere(wallPos, 0.1f);
        if (hitColliders.Length == 0) 
        {
            SpawnPrefab(prefabToSpawn, wallPos, Quaternion.Euler(0, yRotation, 0));
        }
    }

    private void SpawnPrefab(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (prefab == null) return;
        
        // Add a BoxCollider temporarily just so OverlapSphere can detect duplicates 
        // during generation, then destroy it if the prefab doesn't natively have one.
        GameObject obj = Instantiate(prefab, position, rotation, environmentContainer.transform);
        if (obj.GetComponent<Collider>() == null)
        {
            var col = obj.AddComponent<BoxCollider>();
            col.size = new Vector3(gridSize * 0.9f, 2f, 0.1f); // Thin collider for detection
        }
    }
}