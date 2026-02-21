using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using FishNet.Object;
using FishNet.Object.Synchronizing;

public class MasterCQBGenerator : NetworkBehaviour 
{
    public static MasterCQBGenerator Instance;
    public bool IsMapReady { get; private set; }
    public List<Vector3> playerSpawnPoints = new List<Vector3>();

    [System.Serializable]
    public class BuildingConfig
    {
        public string buildingName = "New Building";
        public Vector3 centerPosition;
        public Vector2Int dimensions = new Vector2Int(12, 12);
        public int numberOfFloors = 2;
        
        [Header("Entrances & Verticality")]
        public int exteriorEntrances = 2;
        public int stairsPerFloor = 1;

        [Header("Room Merging")]
        [Range(0f, 1f)] public float globalRoomMergeChance = 0.4f;
        public bool overrideMergeChancePerFloor = false;
        public List<float> perFloorMergeChances = new List<float>();

        public float GetMergeChance(int floorIndex)
        {
            if (overrideMergeChancePerFloor && floorIndex < perFloorMergeChances.Count)
                return perFloorMergeChances[floorIndex];
            return globalRoomMergeChance;
        }
    }

    [Header("Multiplayer Networking")]
    [Tooltip("The shared seed that guarantees all players get the exact same map.")]
    // Modern Fish-Net V4 SyncVar setup
    public readonly SyncVar<int> mapSeed = new SyncVar<int>(-1);

    [Header("Compound Layout")]
    public float gridSize = 4f;
    public float floorHeight = 3.5f; 
    public List<BuildingConfig> buildings = new List<BuildingConfig>();

    [Header("Scaling & Offsets")]
    public float defaultPrefabHeight = 3f;
    public float wallYOffset = 1.5f;
    public float floorYOffset = -0.1f;

    [Header("Generation Rules")]
    public int minRoomSize = 2;
    [Range(0f, 1f)] public float extraDoorChance = 0.2f;
    [Range(0f, 1f)] public float exteriorWindowChance = 0.2f;
    [Range(0f, 1f)] public float lightSpawnChance = 1.0f;

    [Header("Modular Prefabs")]
    public GameObject floorPrefab;
    public GameObject solidWallPrefab;
    public GameObject doorWallPrefab;
    public GameObject windowWallPrefab;
    public GameObject stairsPrefab;
    public GameObject ceilingLightPrefab;

    private GameObject compoundContainer;

    private void Awake()
    {
        Instance = this;
        // Subscribe to the SyncVar change event natively
        mapSeed.OnChange += OnSeedChanged;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        // LATE JOIN FIX: If we join and the seed is already set, generate the map now
        if (mapSeed.Value != -1)
        {
            GenerateCompoundLocal();
        }
    }

    /// <summary>
    /// When the server starts, auto-generate the first map so players
    /// spawn into an already-built environment.
    /// </summary>
    public override void OnStartServer()
    {
        base.OnStartServer();
        Debug.Log($"[SERVER] MasterCQBGenerator is starting on GameObject: {gameObject.name}. " +
                  $"NetworkObjectId: {NetworkObject.ObjectId}");

        if (mapSeed.Value == -1)
        {
            mapSeed.Value = Random.Range(1, 9999999);
        }
    }

    /// <summary>
    /// LINK YOUR UI BUTTON TO THIS METHOD.
    /// Any client or host can click the button to request a new map.
    /// </summary>
    public void UI_RegenerateMapButton()
    {
        if (IsClientStarted)
        {
            ServerRequestNewMap();
        }
    }

    /// <summary>
    /// The Server executes this and updates the SyncVar.
    /// </summary>
    [ServerRpc(RequireOwnership = false)]
    public void ServerRequestNewMap()
    {
        // Update the SyncVar using .Value
        mapSeed.Value = Random.Range(1, 9999999);
    }

    // This hook fires automatically whenever mapSeed.Value changes
    private void OnSeedChanged(int oldSeed, int newSeed, bool asServer)
    {
        if (newSeed == -1) return; // Ignore the default uninitialized state

        // Initialize Unity's random number generator with the synced seed
        Random.InitState(newSeed);
        
        // Generate the map locally using the deterministic seed
        GenerateCompoundLocal();
    }

    [ContextMenu("Generate Compound (Editor Only)")]
    public void EditorGenerateCompound()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("Use ServerRequestNewMap() during runtime for multiplayer syncing.");
            return;
        }
        
        Random.InitState(System.DateTime.Now.Millisecond);
        GenerateCompoundLocal();
    }

    public void ClearMap()
    {
        IsMapReady = false;
        playerSpawnPoints.Clear();
        if (compoundContainer != null)
        {
            if (Application.isPlaying)
                Destroy(compoundContainer);
            else
                DestroyImmediate(compoundContainer);
        }
        compoundContainer = null;
    }

    private void GenerateCompoundLocal()
    {
        ClearMap();
        compoundContainer = new GameObject("CQB_Compound_Environment");
        compoundContainer.transform.position = transform.position;

        foreach (var building in buildings)
        {
            GenerateBuilding(building);
        }

        IsMapReady = true;
    }

    private void GenerateBuilding(BuildingConfig building)
    {
        GameObject buildingParent = new GameObject($"Building_{building.buildingName}");
        buildingParent.transform.SetParent(compoundContainer.transform);

        Vector3 startCorner = building.centerPosition - new Vector3((building.dimensions.x * gridSize) / 2f, 0, (building.dimensions.y * gridSize) / 2f);

        Dictionary<int, List<Vector2Int>> floorStairs = new Dictionary<int, List<Vector2Int>>();
        for (int i = 0; i < building.numberOfFloors - 1; i++) 
        {
            floorStairs[i] = CalculateStairPositions(building.dimensions, building.stairsPerFloor);
        }

        for (int floorIndex = 0; floorIndex < building.numberOfFloors; floorIndex++)
        {
            List<Vector2Int> stairsGoingUp = floorStairs.ContainsKey(floorIndex) ? floorStairs[floorIndex] : new List<Vector2Int>();
            List<Vector2Int> stairsComingDown = floorStairs.ContainsKey(floorIndex - 1) ? floorStairs[floorIndex - 1] : new List<Vector2Int>();

            GenerateFloor(building, floorIndex, startCorner, buildingParent.transform, stairsGoingUp, stairsComingDown);
        }
    }

    private List<Vector2Int> CalculateStairPositions(Vector2Int dims, int count)
    {
        List<Vector2Int> stairs = new List<Vector2Int>();
        int minX = dims.x > 3 ? 1 : 0;
        int maxX = dims.x > 3 ? dims.x - 2 : dims.x - 1;
        int minY = dims.y > 3 ? 1 : 0;
        int maxY = dims.y > 3 ? dims.y - 2 : dims.y - 1;

        for (int i = 0; i < count; i++)
        {
            Vector2Int pos = new Vector2Int(Random.Range(minX, maxX + 1), Random.Range(minY, maxY + 1));
            if (!stairs.Contains(pos)) stairs.Add(pos);
        }
        return stairs;
    }

    private void GenerateFloor(BuildingConfig building, int floorIndex, Vector3 startCorner, Transform buildingParent, List<Vector2Int> stairsGoingUp, List<Vector2Int> holesFromBelow)
    {
        int[,] grid = new int[building.dimensions.x, building.dimensions.y];
        int currentRoomID = 1;

        List<RectInt> initialRooms = new List<RectInt>();
        PartitionSpace(new RectInt(0, 0, building.dimensions.x, building.dimensions.y), initialRooms);

        foreach (var room in initialRooms)
        {
            for (int x = room.xMin; x < room.xMax; x++)
                for (int y = room.yMin; y < room.yMax; y++)
                    grid[x, y] = currentRoomID;
            currentRoomID++;
        }

        MergeRooms(grid, building.dimensions, building.GetMergeChance(floorIndex));
        HashSet<string> doorEdges = CalculateDoors(grid, building.dimensions);

        HashSet<string> exteriorEntrances = new HashSet<string>();
        if (floorIndex == 0 && building.exteriorEntrances > 0)
        {
            exteriorEntrances = CalculateExteriorDoors(building.dimensions, building.exteriorEntrances);
        }

        Build3DGrid(grid, building.dimensions, doorEdges, exteriorEntrances, floorIndex, startCorner, buildingParent, stairsGoingUp, holesFromBelow);
        SpawnLights(initialRooms, floorIndex, startCorner, buildingParent, stairsGoingUp, holesFromBelow);

        // LOGICAL SPAWN SYSTEM: Collect potential player spawn points on the ground floor
        if (floorIndex == 0)
        {
            foreach (var room in initialRooms)
            {
                // Calculate world center of this room
                float centerX = room.xMin + (room.width / 2f);
                float centerY = room.yMin + (room.height / 2f);
                Vector3 spawnPos = startCorner + new Vector3(centerX * gridSize, 1.0f, centerY * gridSize);
                playerSpawnPoints.Add(spawnPos);
            }
        }
    }

    private void PartitionSpace(RectInt space, List<RectInt> rooms)
    {
        bool splitHorizontally = Random.value > 0.5f;
        if (space.width > space.height * 1.5f) splitHorizontally = false;
        else if (space.height > space.width * 1.5f) splitHorizontally = true;

        int maxSplit = (splitHorizontally ? space.height : space.width) - minRoomSize;

        if (maxSplit <= minRoomSize)
        {
            rooms.Add(space);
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

        PartitionSpace(space1, rooms);
        PartitionSpace(space2, rooms);
    }

    private void MergeRooms(int[,] grid, Vector2Int dims, float mergeChance)
    {
        for (int x = 0; x < dims.x - 1; x++)
        {
            for (int y = 0; y < dims.y - 1; y++)
            {
                int myID = grid[x, y];
                if (myID != grid[x + 1, y] && Random.value < mergeChance) ChangeAllIDs(grid, dims, grid[x + 1, y], myID);
                if (myID != grid[x, y + 1] && Random.value < mergeChance) ChangeAllIDs(grid, dims, grid[x, y + 1], myID);
            }
        }
    }

    private void ChangeAllIDs(int[,] grid, Vector2Int dims, int oldID, int newID)
    {
        for (int x = 0; x < dims.x; x++)
        {
            for (int y = 0; y < dims.y; y++)
            {
                if (grid[x, y] == oldID) grid[x, y] = newID;
            }
        }
    }

    private string GetEdgeKey(int x1, int y1, int x2, int y2)
    {
        if (x1 < x2 || (x1 == x2 && y1 < y2)) return $"{x1}_{y1}_{x2}_{y2}";
        return $"{x2}_{y2}_{x1}_{y1}";
    }

    private HashSet<string> CalculateDoors(int[,] grid, Vector2Int dims)
    {
        HashSet<string> doorEdges = new HashSet<string>();
        Dictionary<string, List<string>> edgesBetweenRooms = new Dictionary<string, List<string>>();
        HashSet<int> activeIDs = new HashSet<int>();

        for (int x = 0; x < dims.x; x++)
        {
            for (int y = 0; y < dims.y; y++)
            {
                int id1 = grid[x, y];
                activeIDs.Add(id1);

                if (x < dims.x - 1)
                {
                    int id2 = grid[x + 1, y];
                    if (id1 != id2) AddEdgeToDictionary(edgesBetweenRooms, id1, id2, GetEdgeKey(x, y, x + 1, y));
                }
                if (y < dims.y - 1)
                {
                    int id2 = grid[x, y + 1];
                    if (id1 != id2) AddEdgeToDictionary(edgesBetweenRooms, id1, id2, GetEdgeKey(x, y, x, y + 1));
                }
            }
        }

        if (activeIDs.Count <= 1) return doorEdges;

        List<int> connectedRooms = new List<int>();
        connectedRooms.Add(activeIDs.First());

        while (connectedRooms.Count < activeIDs.Count)
        {
            bool connectionMade = false;
            foreach (var pair in edgesBetweenRooms)
            {
                string[] ids = pair.Key.Split('_');
                int roomA = int.Parse(ids[0]);
                int roomB = int.Parse(ids[1]);

                bool aConnected = connectedRooms.Contains(roomA);
                bool bConnected = connectedRooms.Contains(roomB);

                if (aConnected != bConnected)
                {
                    doorEdges.Add(pair.Value[Random.Range(0, pair.Value.Count)]);
                    connectedRooms.Add(aConnected ? roomB : roomA);
                    connectionMade = true;
                    break;
                }
            }
            if (!connectionMade) break; 
        }

        foreach (var pair in edgesBetweenRooms)
        {
            if (Random.value < extraDoorChance) doorEdges.Add(pair.Value[Random.Range(0, pair.Value.Count)]);
        }

        return doorEdges;
    }

    private void AddEdgeToDictionary(Dictionary<string, List<string>> dict, int id1, int id2, string edgeKey)
    {
        string pairKey = (id1 < id2) ? $"{id1}_{id2}" : $"{id2}_{id1}";
        if (!dict.ContainsKey(pairKey)) dict[pairKey] = new List<string>();
        dict[pairKey].Add(edgeKey);
    }

    private HashSet<string> CalculateExteriorDoors(Vector2Int dims, int count)
    {
        List<string> perimeter = new List<string>();
        for (int x = 0; x < dims.x; x++)
        {
            perimeter.Add($"S_{x}_0"); 
            perimeter.Add($"N_{x}_{dims.y - 1}"); 
        }
        for (int y = 0; y < dims.y; y++)
        {
            perimeter.Add($"W_0_{y}"); 
            perimeter.Add($"E_{dims.x - 1}_{y}"); 
        }

        HashSet<string> entrances = new HashSet<string>();
        for (int i = 0; i < count && perimeter.Count > 0; i++)
        {
            int index = Random.Range(0, perimeter.Count);
            entrances.Add(perimeter[index]);
            perimeter.RemoveAt(index);
        }
        return entrances;
    }

    private void Build3DGrid(int[,] grid, Vector2Int dims, HashSet<string> doorEdges, HashSet<string> exteriorEntrances, int floorIndex, Vector3 startCorner, Transform parent, List<Vector2Int> stairsGoingUp, List<Vector2Int> holesFromBelow)
    {
        float floorBaseY = floorIndex * floorHeight;
        float yMultiplier = floorHeight / defaultPrefabHeight; 

        for (int x = 0; x < dims.x; x++)
        {
            for (int y = 0; y < dims.y; y++)
            {
                Vector2Int currentTile = new Vector2Int(x, y);
                Vector3 tileCenter = startCorner + new Vector3(x * gridSize + (gridSize / 2f), floorBaseY, y * gridSize + (gridSize / 2f));
                
                bool isStairUp = stairsGoingUp.Contains(currentTile);
                bool isHole = holesFromBelow.Contains(currentTile);

                if (!isHole)
                {
                    SpawnPrefab(floorPrefab, tileCenter + new Vector3(0, floorYOffset, 0), 0, parent);
                }

                if (isStairUp)
                {
                    float[] rotations = { 0f, 90f, 180f, 270f };
                    GameObject stairObj = SpawnPrefab(stairsPrefab, tileCenter, rotations[Random.Range(0, 4)], parent);
                    
                    if (stairObj != null) stairObj.transform.localScale = new Vector3(1, yMultiplier, 1);
                }

                int myID = grid[x, y];

                if (x == dims.x - 1) SpawnWall(tileCenter, 90, floorBaseY, true, exteriorEntrances.Contains($"E_{x}_{y}"), yMultiplier, parent);
                else if (myID != grid[x + 1, y]) SpawnWall(tileCenter, 90, floorBaseY, false, doorEdges.Contains(GetEdgeKey(x, y, x + 1, y)), yMultiplier, parent);

                if (y == dims.y - 1) SpawnWall(tileCenter, 0, floorBaseY, true, exteriorEntrances.Contains($"N_{x}_{y}"), yMultiplier, parent);
                else if (myID != grid[x, y + 1]) SpawnWall(tileCenter, 0, floorBaseY, false, doorEdges.Contains(GetEdgeKey(x, y, x, y + 1)), yMultiplier, parent);

                if (x == 0) SpawnWall(tileCenter, 270, floorBaseY, true, exteriorEntrances.Contains($"W_{x}_{y}"), yMultiplier, parent);
                if (y == 0) SpawnWall(tileCenter, 180, floorBaseY, true, exteriorEntrances.Contains($"S_{x}_{y}"), yMultiplier, parent);
            }
        }
    }

    private void SpawnLights(List<RectInt> baseRooms, int floorIndex, Vector3 startCorner, Transform parent, List<Vector2Int> stairsGoingUp, List<Vector2Int> holesFromBelow)
    {
        if (ceilingLightPrefab == null) return;
        
        float floorBaseY = floorIndex * floorHeight;
        float dynamicLightYOffset = floorHeight - 0.2f; 

        foreach (var room in baseRooms)
        {
            if (Random.value > lightSpawnChance) continue;

            float centerGridX = room.x + (room.width / 2f);
            float centerGridY = room.y + (room.height / 2f);

            Vector3 lightPos = startCorner + new Vector3(centerGridX * gridSize, floorBaseY + dynamicLightYOffset, centerGridY * gridSize);

            int centerTileX = Mathf.FloorToInt(centerGridX);
            int centerTileY = Mathf.FloorToInt(centerGridY);
            Vector2Int centerTile = new Vector2Int(centerTileX, centerTileY);

            if (holesFromBelow.Contains(centerTile) || stairsGoingUp.Contains(centerTile))
                continue;

            SpawnPrefab(ceilingLightPrefab, lightPos, 0, parent);
        }
    }

    private void SpawnWall(Vector3 tileCenter, float yRotation, float floorBaseY, bool isExterior, bool isDoor, float yMultiplier, Transform parent)
    {
        Vector3 offset = Vector3.zero;
        if (yRotation == 0) offset = new Vector3(0, 0, gridSize / 2f);
        if (yRotation == 90) offset = new Vector3(gridSize / 2f, 0, 0);
        if (yRotation == 180) offset = new Vector3(0, 0, -gridSize / 2f);
        if (yRotation == 270) offset = new Vector3(-gridSize / 2f, 0, 0);

        Vector3 wallPos = tileCenter + offset;
        wallPos.y = floorBaseY + wallYOffset;

        GameObject prefabToSpawn = solidWallPrefab;

        if (isDoor) prefabToSpawn = doorWallPrefab;
        else if (isExterior && Random.value < exteriorWindowChance) prefabToSpawn = windowWallPrefab;

        GameObject spawnedWall = SpawnPrefab(prefabToSpawn, wallPos, yRotation, parent);
        
        if (spawnedWall != null) spawnedWall.transform.localScale = new Vector3(1, yMultiplier, 1);
    }

    private GameObject SpawnPrefab(GameObject prefab, Vector3 position, float yRotation, Transform parent)
    {
        if (prefab == null) return null;
        return Instantiate(prefab, position, Quaternion.Euler(0, yRotation, 0), parent);
    }

    private void OnDrawGizmos()
    {
        if (buildings == null) return;

        foreach (var b in buildings)
        {
            Gizmos.color = new Color(0, 0.5f, 1f, 0.3f); 
            Vector3 physicalSize = new Vector3(b.dimensions.x * gridSize, b.numberOfFloors * floorHeight, b.dimensions.y * gridSize);
            Vector3 centerPos = b.centerPosition + Vector3.up * (physicalSize.y / 2f);
            
            Gizmos.DrawCube(centerPos, physicalSize);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(centerPos, physicalSize);
        }
    }
}