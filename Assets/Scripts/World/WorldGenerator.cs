using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Builds a level from a seed and keeps its squirrels topped up. It builds the ground and the walls of the map
/// plan (G2), places the spawn point, the Secret, the shrine chains (G3) and the scenic spots, gives every
/// room a role (G4: sanctuary, lair, guarded garden, hidden garden or woodland), puts flower plants into
/// the gardens and the woodland, and trees, stones, bushes and fruit into woodland and garden rooms. Then
/// it bakes the NavMesh, checks that every shrine stands on it, and places monks near shrines, pilgrims at
/// scenic spots, squirrel groups in woodland away from lairs, lions in lairs and guarded gardens, and the
/// player. Each part is created under a switched-off root and switched on at once, so every object is
/// fully set up before its Awake runs. The same seed always gives the same layout. When a shrine finds
/// no free spot or cannot be reached, it clears the level and tries the next sub-seed. During play,
/// every squirrel that is lost is replaced out of the player's sight.
/// </summary>
public class WorldGenerator : MonoBehaviour
{
    // A place already taken, with the free distance it keeps around itself.
    private struct Spot
    {
        public Vector3 position;
        public float radius;

        public Spot(Vector3 position, float radius)
        {
            this.position = position;
            this.radius = radius;
        }
    }

    // One way to build a wall: its props, spacing, height change and the split levels it may
    // appear on. The name is the element name in the inspector.
    [System.Serializable]
    private class BoundaryStyle
    {
        public string name = "Style";
        // Props placed along the wall, picked at random. They need no colliders.
        public GameObject[] prefabs;
        // Distance between props along the wall.
        public float spacing = 3f;
        // How far a prop may move sideways from the wall line.
        public float sideJitter = 0.5f;
        // Props sit this far to either side, alternating, instead of on the line (ravine rims).
        public float rimOffset;
        public float minScale = 0.8f;
        public float maxScale = 1.2f;
        // Turns each prop along the wall (ruined walls) instead of a random turn.
        public bool alignToRun;
        // Extra turn for aligned props whose long side is not their z axis.
        public float alignYawOffset;
        // Raises (cliff) or lowers (ravine) the ground along the wall, in meters. 0 keeps it flat.
        public float heightOffset;
        // Split levels the style may be used on. The map edge counts as level 0.
        public int minLevel = 1;
        public int maxLevel = 99;
        // Relative chance among the styles allowed on a level.
        public float weight = 1f;
        // Floor layer the ground shader paints near this wall: 0 base, 1 ravine, 2 corrupted,
        // 3 rock. It fades into the base layer over the ground blend width.
        [Range(0, 3)] public int groundLayer;

        public BoundaryStyle()
        {
        }

        public BoundaryStyle(string name, float heightOffset, int minLevel, int maxLevel, float weight,
                             float spacing, float minScale, float maxScale, float rimOffset, bool alignToRun)
        {
            this.name = name;
            this.heightOffset = heightOffset;
            this.minLevel = minLevel;
            this.maxLevel = maxLevel;
            this.weight = weight;
            this.spacing = spacing;
            this.minScale = minScale;
            this.maxScale = maxScale;
            this.rimOffset = rimOffset;
            this.alignToRun = alignToRun;
            sideJitter = alignToRun ? 0.1f : 0.5f;
        }
    }

    // One closed stretch of a wall in world space, from a to b, with its style (may be null).
    private struct Stretch
    {
        public Vector3 a;
        public Vector3 b;
        public BoundaryStyle style;

        public Stretch(Vector3 a, Vector3 b, BoundaryStyle style)
        {
            this.a = a;
            this.b = b;
            this.style = style;
        }
    }

    // An open edge between two cells of different terrace heights. The ground ramps
    // linearly across the wall line from the height before it (the smaller coordinate) to
    // the height after it, within half of the ramp length on each side.
    private struct Ramp
    {
        // True when the wall line runs north to south, so the ramp is crossed along x.
        public bool crossesX;
        // World x (crossesX) or z of the wall line.
        public float line;
        // World z (crossesX) or x where the opening starts and ends along the line.
        public float from;
        public float to;
        public float before;
        public float after;
        public float half;
    }

    // One level of the game: the map size, the counts and the terrain options its run uses.
    [System.Serializable]
    private class LevelSettings
    {
        public string name = "Level";
        public float mapSize = 100f;
        public int chains = 1;
        public int trees = 25;
        public int stones = 12;
        public int bushes = 15;
        public int flowerPlants = 16;
        public int lairs = 1;
        public int lairMinSteps = 5;
        public int guardedGardens = 1;
        public int hiddenGardens = 1;
        public int pilgrims = 3;
        public int monks = 2;
        public int squirrels = 8;
        public int scenicSpots = 3;
        public bool terraces;
        public bool cliffs;

        public LevelSettings()
        {
        }

        public LevelSettings(string name, float mapSize, int chains, int trees, int stones, int bushes,
                             int flowerPlants, int lairs, int lairMinSteps, int guardedGardens, int hiddenGardens,
                             int pilgrims, int monks, int squirrels, int scenicSpots, bool terraces, bool cliffs)
        {
            this.name = name;
            this.mapSize = mapSize;
            this.chains = chains;
            this.trees = trees;
            this.stones = stones;
            this.bushes = bushes;
            this.flowerPlants = flowerPlants;
            this.lairs = lairs;
            this.lairMinSteps = lairMinSteps;
            this.guardedGardens = guardedGardens;
            this.hiddenGardens = hiddenGardens;
            this.pilgrims = pilgrims;
            this.monks = monks;
            this.squirrels = squirrels;
            this.scenicSpots = scenicSpots;
            this.terraces = terraces;
            this.cliffs = cliffs;
        }
    }

    // What a room is used for (G4). Woodland is every room without another role.
    private enum RoomRole
    {
        Woodland,
        Sanctuary,
        Lair,
        GuardedGarden,
        HiddenGarden
    }

    // Free distance reserved along every wall, so nothing old-style is placed inside it.
    private const float WallReserveRadius = 1.5f;

    // Above this many pairings, the chains are linked one tier at a time instead of all at once.
    private const long MaxChainCombinations = 200000;

    // Width of the ring around a shrine or scenic spot in which a monk or pilgrim starts.
    private const float NpcRingWidth = 4f;

    // Random points tried for the Secret, for a free spot near a target, or for a respawn.
    private const int SearchTries = 30;

    // How far from a point the NavMesh is searched when something is placed on it.
    private const float NavSampleDistance = 3f;

    // Height of the invisible walls around the map.
    private const float WallHeight = 5f;

    [Header("Scene")]
    [SerializeField] private Player player;
    [SerializeField] private GameManager gameManager;
    // The NavMeshSurface on the floor. It is rebuilt after the level is placed.
    [SerializeField] private NavMeshSurface surface;
    // When not zero, this seed is used instead of the run's seed, to replay one layout.
    [SerializeField] private int debugSeed;

    [Header("Levels")]
    // When a run starts, GameManager picks a level and its row overrides the map size, the
    // counts and the terrain options in the inspector below. Empty keeps the inspector values.
    [SerializeField] private LevelSettings[] levels = DefaultLevels();
    // Cliff styles (a positive height offset) may be picked for wall runs. Set by the level.
    [SerializeField] private bool cliffs = true;

    [Header("Map")]
    // Side length of the square play area, centered on this object. This object should sit
    // at the center of the floor's top surface.
    [SerializeField] private float mapSize = 100f;
    // Margin along each edge that the old scattering keeps free.
    [SerializeField] private float borderWidth = 5f;
    // Invisible walls just outside the ring, so the player cannot slip through a gap.
    [SerializeField] private bool addWalls = true;
    // Layouts tried before the last one is used even when it has a problem.
    [SerializeField] private int maxAttempts = 10;

    [Header("Map plan (V2)")]
    // Side length of one grid cell. The plan covers mapSize / cellSize cells along each side.
    [SerializeField] private float cellSize = 10f;
    // A room is never narrower than this many cells.
    [SerializeField] private int minRoomSize = 2;
    // A region wider or longer than this many cells is always split.
    [SerializeField] private int maxRoomSize = 6;
    // Chance that a region small enough to be a room stops splitting.
    [SerializeField, Range(0f, 1f)] private float stopChance = 0.3f;
    // One opening in a wall for every this many cells of its length, at least one.
    [SerializeField] private int cellsPerOpening = 15;
    // Chance that each closed wall edge is opened afterwards, for loops and shortcuts.
    [SerializeField, Range(0f, 1f)] private float extraOpeningChance = 0.05f;
    // Draws the plan in the Scene view: walls by split level, dead-end rooms in magenta.
    [SerializeField] private bool drawPlan = true;

    [Header("Ground and boundaries (V2)")]
    // Material of the generated floor.
    [SerializeField] private Material groundMaterial;
    // Side length of one floor mesh chunk.
    [SerializeField] private float chunkSize = 50f;
    // Distance between floor vertices. Smaller gives sharper cliffs and more vertices.
    [SerializeField] private float vertexSpacing = 1f;
    // Meters per repeat of the floor texture.
    [SerializeField] private float uvTileSize = 10f;
    // Half width of the flat top of a cliff or bottom of a ravine.
    [SerializeField] private float crestHalfWidth = 0.5f;
    // Width of the slope from a cliff top or ravine bottom down or up to the floor.
    [SerializeField] private float slopeWidth = 1.5f;
    // Thickness of the invisible blocker along every closed wall.
    [SerializeField] private float blockerThickness = 1f;
    // The blocker reaches this far above and below the floor.
    [SerializeField] private float blockerHeight = 4f;

    [Header("Ground look")]
    // Distance from a wall over which its floor layer fades out into the base layer. The
    // layer weights go into the vertex colors (R base, G ravine, B corrupted, A rock).
    [SerializeField] private float groundBlendWidth = 5f;
    // Floor tint by height, written into UV2 for the ground shader. The gradient's left end is
    // at tintLowHeight and its right end at tintHighHeight.
    [SerializeField] private Gradient heightTint = DefaultHeightTint();
    [SerializeField] private float tintLowHeight = -3f;
    [SerializeField] private float tintHighHeight = 12f;

    [Header("Water (G5)")]
    // Material of the water plane. No water is made when this is empty.
    [SerializeField] private Material waterMaterial;
    // Height of the water surface relative to the floor. Water shows wherever the ground lies
    // lower, which is along ravines.
    [SerializeField] private float waterLevel = -2f;


    [Header("Terraces (beta)")]
    // When on, a cliff wall raises one side of its split for good and every region inside
    // inherits that height, so the map climbs in steps. Openings between heights get ramps.
    [SerializeField] private bool terraces;
    // Highest a region may climb above the base floor.
    [SerializeField] private float maxTerraceHeight = 6f;
    // Shortest ramp across an opening, half on each side of the wall line.
    [SerializeField] private float rampLength = 6f;
    // Meters of ramp per meter of height, so taller steps get longer ramps (up to 90 percent
    // of a cell) and the slope stays walkable.
    [SerializeField] private float rampRunPerRise = 1.5f;
    // Largest height difference across an opening. Higher rooms next to an opening are
    // lowered until every ramp stays within it, so every ramp can be walked.
    [SerializeField] private float maxOpeningRise = 6f;

    // Style of the four map edges.
    [SerializeField]
    private BoundaryStyle perimeterStyle =
        Layered(new BoundaryStyle("Map edge", 3f, 0, 0, 1f, 3f, 1f, 1.5f, 0f, false), 3);
    // Styles for the wall runs, picked by split level and weight.
    [SerializeField] private BoundaryStyle[] boundaryStyles = DefaultStyles();

    [Header("Shrines")]
    [SerializeField] private Shrine normalShrinePrefab;
    [SerializeField] private Shrine secretShrinePrefab;
    [SerializeField] private int chains = 3;
    [SerializeField] private int shrinesPerChain = 3;
    // The Secret goes to a dead-end room picked at random among those at least this share of
    // the farthest dead end's walking distance from the spawn.
    [SerializeField, Range(0f, 1f)] private float secretDistanceShare = 0.75f;

    // Optional bonus shrines, one of each per level when assigned (system 18).
    [SerializeField] private Shrine bonusSpeedShrinePrefab;
    [SerializeField] private Shrine bonusVisionShrinePrefab;

    [Header("Level objects")]
    [SerializeField] private GameObject[] treePrefabs;
    [SerializeField] private GameObject[] stonePrefabs;
    [SerializeField] private GameObject[] bushPrefabs;
    [SerializeField] private GameObject flowerPlantPrefab;
    [SerializeField] private GameObject fruitPrefab;
    [SerializeField] private int trees = 70;
    [SerializeField] private int stones = 35;
    [SerializeField] private int bushes = 40;
    // Flower plants in all, the guarded and hidden garden plants included.
    [SerializeField] private int flowerPlants = 40;
    // Loose fruit on top of one for each pilgrim and monk.
    [SerializeField] private int extraFruit = 10;
    // Empty places pilgrims visit to rest and look around. Nothing else is placed on them.
    [SerializeField] private int scenicSpots = 8;

    [Header("Characters")]
    [SerializeField] private Npc pilgrimPrefab;
    [SerializeField] private Npc monkPrefab;
    [SerializeField] private Squirrel squirrelPrefab;
    [SerializeField] private Lion lionPrefab;
    [SerializeField] private int pilgrims = 6;
    [SerializeField] private int monks = 2;
    [SerializeField] private int squirrels = 14;
    [SerializeField] private int minGroupSize = 3;
    [SerializeField] private int maxGroupSize = 5;
    // Squirrels start within this distance of their group's centre.
    [SerializeField] private float groupSpread = 2f;
    // No lion starts closer to the spawn point than this.
    [SerializeField] private float lionSafeDistance = 25f;


    [Header("Regions (G4)")]
    // Rooms with their own lions, spread far apart by walking distance.
    [SerializeField] private int lairs = 3;
    // Every cell of a lair room is at least this many walking steps from the spawn.
    [SerializeField] private int lairMinSteps = 8;
    [SerializeField] private int lionsPerLair = 1;
    // Rich gardens one door away from a lair, or in the lair itself when it has no free neighbour.
    [SerializeField] private int guardedGardens = 2;
    [SerializeField] private int flowersPerGuardedGarden = 6;
    [SerializeField] private int guardiansPerGarden = 1;
    // Gardens in dead-end rooms other than the Secret's room.
    [SerializeField] private int hiddenGardens = 3;
    [SerializeField] private int flowersPerHiddenGarden = 4;
    // The other flower plants grow in woodland in clusters of this size, with a few single plants.
    [SerializeField] private int minClusterSize = 3;
    [SerializeField] private int maxClusterSize = 4;
    [SerializeField, Range(0f, 1f)] private float singleFlowerChance = 0.2f;
    // The plants of a cluster stand within this distance of its first plant.
    [SerializeField] private float clusterSpread = 2.5f;
    // Flowers one flower plant gives.
    [SerializeField] private int flowersPerPlant = 1;
    // Wanted surplus of safe flowers (outside guarded gardens) over the flowers the normal
    // shrines need. May be negative, so the player must visit guarded gardens. Only logged.
    [SerializeField] private int minSafeMargin;
    // Squirrel groups start at least this many walking steps from every lair cell.
    [SerializeField] private int squirrelLairSteps = 3;


    [Header("Squirrel respawn")]
    // Seconds after a squirrel is lost before a new one appears.
    [SerializeField] private float respawnSeconds = 20f;
    // A new squirrel appears at least this far beyond the player's vision radius.
    [SerializeField] private float respawnMargin = 5f;

    [Header("Start")]
    [SerializeField] private int startingClues = 2;
    // Nothing else is placed this close to the spawn point.
    [SerializeField] private float spawnClearRadius = 4f;

    [Header("Free distance around each kind")]
    [SerializeField] private float shrineSpacing = 4f;
    [SerializeField] private float treeSpacing = 1.5f;
    [SerializeField] private float stoneSpacing = 1.5f;
    [SerializeField] private float bushSpacing = 1f;
    [SerializeField] private float smallSpacing = 0.5f;
    [SerializeField] private float characterSpacing = 2f;

    private readonly List<Spot> taken = new List<Spot>();
    private readonly List<Shrine> placedShrines = new List<Shrine>();
    private readonly List<float> respawnTimes = new List<float>();

    private System.Random rng;
    private Transform levelRoot;
    private Transform creatureRoot;
    private Transform stagingRoot;
    private Vector3 spawn;
    private int spawnCell;
    // Cells taken by the spawn, the shrines and the scenic spots.
    private readonly HashSet<int> usedCells = new HashSet<int>();
    // Cells of the placed shrines and positions of the scenic spots.
    private readonly List<int> shrineCells = new List<int>();
    private readonly List<Vector3> scenicPositions = new List<Vector3>();
    // The role of every region by region index. Only rooms are used. Null before G4 runs.
    private RoomRole[] roomRoles;
    private readonly List<int> lairRooms = new List<int>();
    // The guarded gardens. A lair room is listed here too when it is its own garden.
    private readonly List<int> guardedRooms = new List<int>();
    private readonly List<int> hiddenRooms = new List<int>();
    // Cells of woodland and garden rooms, where trees, stones, bushes and fruit go.
    private readonly List<int> scatterCells = new List<int>();
    private readonly List<int> woodlandCells = new List<int>();

    // Why candidate spots were turned down since the last ResetClaimCounts, for warnings.
    private int rejectedOutside;
    private int rejectedTaken;
    private int rejectedNearSpawn;
    private int rejectedNoNavMesh;

    // Gizmo marks of the last layout (positions and colors) and chain links as point pairs.
    private readonly List<Vector3> markPoints = new List<Vector3>();
    private readonly List<Color> markColors = new List<Color>();
    private readonly List<Vector3> linkPoints = new List<Vector3>();

    // Colors of the walls in the gizmos, by split level: 1, 2, 3, then 4 and deeper.
    private static readonly Color[] LevelColors =
    {
        new Color(0.9f, 0.2f, 0.2f),
        new Color(1f, 0.6f, 0.1f),
        new Color(1f, 0.95f, 0.2f),
        new Color(0.4f, 0.85f, 0.3f)
    };

    private MapPlan plan;

    private readonly List<Stretch> stretches = new List<Stretch>();

    // Number of floor layers the ground shader blends. Layer 0 is the base and needs no grid.
    private const int GroundLayers = 4;

    // While the floor is built: the weight of layers 1 to 3 at every vertex of a grid over the
    // plan, with its origin and size in vertices. Freed once the floor is built.
    private float[][] layerWeights;
    private Vector3 layerOrigin;
    private int layerColumns;
    private int layerRows;
    // The stretches whose style changes the ground height.
    private readonly List<Stretch> heightStretches = new List<Stretch>();
    // The style picked for each wall run, by run index.
    private BoundaryStyle[] runStyles;
    // Terrace height of every cell, and the ramps touching each cell (null where none).
    // Empty while terraces are off.
    private float[] cellTerrace;
    private List<Ramp>[] cellRamps;
    // Floor meshes made at runtime. They are not destroyed with their objects, so ClearLevel does it.
    private readonly List<Mesh> groundMeshes = new List<Mesh>();

    /// <summary>The seed and summary of the last plan, for the inspector. Empty before the first plan.</summary>
    public string PlanSummary { get; private set; } = "";

    private void Awake()
    {
        // Respawned squirrels are made here first, switched off, so their Awake waits
        // until the player and the group are set.
        stagingRoot = NewRoot("Staging");
    }

    private void OnEnable()
    {
        Squirrel.Lost += OnSquirrelLost;
    }

    private void OnDisable()
    {
        Squirrel.Lost -= OnSquirrelLost;
    }

    private void Update()
    {
        for (int i = respawnTimes.Count - 1; i >= 0; i--)
        {
            if (Time.time < respawnTimes[i])
                continue;

            respawnTimes.RemoveAt(i);
            RespawnSquirrel();
        }
    }

    /// <summary>Number of levels in the level table, at least 1.</summary>
    public int LevelCount => levels != null && levels.Length > 0 ? levels.Length : 1;

    /// <summary>
    /// Copies the row of a level (1 to LevelCount) into the map size, counts and terrain
    /// options. Call it before Generate. Does nothing when the level table is empty.
    /// </summary>
    public void ApplyLevel(int level)
    {
        if (levels == null || levels.Length == 0)
        {
            return;
        }

        LevelSettings settings = levels[Mathf.Clamp(level, 1, levels.Length) - 1];
        mapSize = Mathf.Max(cellSize * 4f, settings.mapSize);
        chains = Mathf.Clamp(settings.chains, 1, 6);
        trees = Mathf.Max(0, settings.trees);
        stones = Mathf.Max(0, settings.stones);
        bushes = Mathf.Max(0, settings.bushes);
        flowerPlants = Mathf.Max(0, settings.flowerPlants);
        lairs = Mathf.Max(0, settings.lairs);
        lairMinSteps = Mathf.Max(0, settings.lairMinSteps);
        guardedGardens = Mathf.Max(0, settings.guardedGardens);
        hiddenGardens = Mathf.Max(0, settings.hiddenGardens);
        pilgrims = Mathf.Max(0, settings.pilgrims);
        monks = Mathf.Max(0, settings.monks);
        squirrels = Mathf.Max(0, settings.squirrels);
        scenicSpots = Mathf.Max(0, settings.scenicSpots);
        terraces = settings.terraces;
        cliffs = settings.cliffs;
    }

    // Builds the level for the seed. GameManager calls this once at the start of a run.
    public void Generate(int seed)
    {
        if (!ReferencesReady())
            return;

        if (debugSeed != 0)
            seed = debugSeed;

        BuildPlan(seed);

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            rng = new System.Random(seed + attempt);
            ClearLevel();

            if (!BuildLevel())
            {
                Debug.Log("WorldGenerator: a shrine found no free spot on attempt " +
                          (attempt + 1) + ", trying the next sub-seed.", this);
                continue;
            }

            surface.BuildNavMesh();
            if (ShrinesReachable())
            {
                PlaceCreatures();
                PlacePlayer();
                return;
            }

            Debug.Log("WorldGenerator: a shrine could not be reached on attempt " +
                      (attempt + 1) + ", trying the next sub-seed.", this);
        }

        Debug.LogError("WorldGenerator found no layout without a problem. " +
                       "The last one is used.", this);
        levelRoot.gameObject.SetActive(true);
        surface.BuildNavMesh();
        PlaceCreatures();
        PlacePlayer();
    }

    // Keeps the tuning values in a sensible range when they are edited in the inspector.
    private void OnValidate()
    {
        mapSize = Mathf.Max(20f, mapSize);
        borderWidth = Mathf.Max(0.5f, borderWidth);
        maxAttempts = Mathf.Max(1, maxAttempts);
        chains = Mathf.Clamp(chains, 1, 6);
        shrinesPerChain = Mathf.Max(1, shrinesPerChain);
        trees = Mathf.Max(0, trees);
        stones = Mathf.Max(0, stones);
        bushes = Mathf.Max(0, bushes);
        flowerPlants = Mathf.Max(0, flowerPlants);
        extraFruit = Mathf.Max(0, extraFruit);
        scenicSpots = Mathf.Max(0, scenicSpots);
        pilgrims = Mathf.Max(0, pilgrims);
        monks = Mathf.Max(0, monks);
        squirrels = Mathf.Max(0, squirrels);
        minGroupSize = Mathf.Max(1, minGroupSize);
        maxGroupSize = Mathf.Max(minGroupSize, maxGroupSize);
        groupSpread = Mathf.Max(0f, groupSpread);
        lionSafeDistance = Mathf.Max(0f, lionSafeDistance);
        respawnSeconds = Mathf.Max(0f, respawnSeconds);
        respawnMargin = Mathf.Max(0f, respawnMargin);
        startingClues = Mathf.Max(0, startingClues);
        spawnClearRadius = Mathf.Max(0f, spawnClearRadius);
        shrineSpacing = Mathf.Max(0.1f, shrineSpacing);
        treeSpacing = Mathf.Max(0.1f, treeSpacing);
        stoneSpacing = Mathf.Max(0.1f, stoneSpacing);
        bushSpacing = Mathf.Max(0.1f, bushSpacing);
        smallSpacing = Mathf.Max(0.1f, smallSpacing);
        characterSpacing = Mathf.Max(0.1f, characterSpacing);
        cellSize = Mathf.Max(1f, cellSize);
        minRoomSize = Mathf.Max(1, minRoomSize);
        maxRoomSize = Mathf.Max(minRoomSize, maxRoomSize);
        cellsPerOpening = Mathf.Max(1, cellsPerOpening);
        chunkSize = Mathf.Max(5f, chunkSize);
        vertexSpacing = Mathf.Max(0.25f, vertexSpacing);
        uvTileSize = Mathf.Max(0.1f, uvTileSize);
        groundBlendWidth = Mathf.Max(0f, groundBlendWidth);
        tintHighHeight = Mathf.Max(tintLowHeight + 0.1f, tintHighHeight);
        crestHalfWidth = Mathf.Max(0f, crestHalfWidth);
        slopeWidth = Mathf.Max(0.1f, slopeWidth);
        blockerThickness = Mathf.Max(0.1f, blockerThickness);
        blockerHeight = Mathf.Max(0.5f, blockerHeight);
        maxTerraceHeight = Mathf.Max(0f, maxTerraceHeight);
        rampLength = Mathf.Max(1f, rampLength);
        rampRunPerRise = Mathf.Max(1f, rampRunPerRise);
        maxOpeningRise = Mathf.Max(0.5f, maxOpeningRise);
        lairs = Mathf.Max(0, lairs);
        lairMinSteps = Mathf.Max(0, lairMinSteps);
        lionsPerLair = Mathf.Max(0, lionsPerLair);
        guardedGardens = Mathf.Max(0, guardedGardens);
        flowersPerGuardedGarden = Mathf.Max(0, flowersPerGuardedGarden);
        guardiansPerGarden = Mathf.Max(0, guardiansPerGarden);
        hiddenGardens = Mathf.Max(0, hiddenGardens);
        flowersPerHiddenGarden = Mathf.Max(0, flowersPerHiddenGarden);
        minClusterSize = Mathf.Max(1, minClusterSize);
        maxClusterSize = Mathf.Max(minClusterSize, maxClusterSize);
        clusterSpread = Mathf.Max(0.5f, clusterSpread);
        flowersPerPlant = Mathf.Max(1, flowersPerPlant);
        squirrelLairSteps = Mathf.Max(0, squirrelLairSteps);
    }

    /// <summary>
    /// Builds a plan from a new random seed and logs the seed, so it can be put in Debug Seed.
    /// Works in Edit mode too: the plan is only drawn, nothing is placed.
    /// </summary>
    [ContextMenu("Preview plan with a new seed")]
    public void PreviewNewPlan()
    {
        BuildPlan(Random.Range(1, int.MaxValue));
    }

    /// <summary>Builds and draws the plan of Debug Seed.</summary>
    [ContextMenu("Preview plan with the debug seed")]
    public void PreviewDebugPlan()
    {
        if (debugSeed == 0)
        {
            Debug.LogWarning("WorldGenerator: Debug Seed is 0, so there is no seed to preview.", this);
            return;
        }

        BuildPlan(debugSeed);
    }

    /// <summary>Starts a new run with a new seed. Play mode only.</summary>
    [ContextMenu("Reroll run (Play mode)")]
    public void RerollRun()
    {
        if (!Application.isPlaying || gameManager == null)
        {
            Debug.LogWarning("WorldGenerator: Reroll works only in Play mode with the GameManager set.", this);
            return;
        }

        gameManager.NewRun();
    }

    // Makes the map plan for the seed with its own random numbers, so the old layout of a seed
    // stays the same.
    private void BuildPlan(int seed)
    {
        int cells = Mathf.Max(1, Mathf.FloorToInt(mapSize / cellSize));
        plan = new MapPlan(cells, cells, minRoomSize, maxRoomSize, stopChance, cellsPerOpening,
                           extraOpeningChance, new System.Random(seed));
        roomRoles = null;
        PlanSummary = "Seed " + seed + ": " + plan.Describe();
        Debug.Log("WorldGenerator plan. " + PlanSummary, this);
    }

    // Draws the last plan in the Scene view: the outline in white, each wall in the color of its
    // split level with gaps at its openings, and a magenta box in every room with one entrance.
    private void OnDrawGizmos()
    {
        if (!drawPlan || plan == null)
        {
            return;
        }

        Vector3 origin = PlanOrigin();
        Vector3 size = new Vector3(plan.Width * cellSize, 0f, plan.Height * cellSize);
        Gizmos.color = Color.white;
        Gizmos.DrawWireCube(origin + size * 0.5f, size);

        for (int r = 0; r < plan.Runs.Count; r++)
        {
            MapPlan.WallRun run = plan.Runs[r];
            Gizmos.color = LevelColors[Mathf.Clamp(run.Level - 1, 0, LevelColors.Length - 1)];
            for (int i = 0; i < run.Length; i++)
            {
                if (run.Open[i])
                {
                    continue;
                }

                Vector3 a = run.Horizontal ? CornerPoint(origin, run.Start + i, run.Line)
                                           : CornerPoint(origin, run.Line, run.Start + i);
                Vector3 b = run.Horizontal ? CornerPoint(origin, run.Start + i + 1, run.Line)
                                           : CornerPoint(origin, run.Line, run.Start + i + 1);
                Gizmos.DrawLine(a, b);
            }
        }

        Gizmos.color = Color.magenta;
        for (int i = 0; i < plan.Rooms.Count; i++)
        {
            MapPlan.Region room = plan.Regions[plan.Rooms[i]];
            if (room.Entrances != 1)
            {
                continue;
            }

            Vector3 center = CornerPoint(origin, room.X, room.Y)
                             + new Vector3(room.Width, 0f, room.Height) * (cellSize * 0.5f);
            Gizmos.DrawWireCube(center, new Vector3(room.Width * cellSize * 0.8f, 1f,
                                                    room.Height * cellSize * 0.8f));
        }


        // Room roles of the last layout: sanctuary light blue, lair red, guarded garden orange,
        // hidden garden violet. Woodland is not drawn.
        if (roomRoles != null && roomRoles.Length == plan.Regions.Count)
        {
            for (int i = 0; i < plan.Rooms.Count; i++)
            {
                MapPlan.Region room = plan.Regions[plan.Rooms[i]];
                RoomRole role = roomRoles[room.Index];
                if (role == RoomRole.Woodland)
                {
                    continue;
                }

                Gizmos.color = RoleColor(role);
                Vector3 center = CornerPoint(origin, room.X, room.Y)
                                 + new Vector3(room.Width, 0f, room.Height) * (cellSize * 0.5f);
                Gizmos.DrawWireCube(center, new Vector3(room.Width * cellSize * 0.6f, 3f,
                                                        room.Height * cellSize * 0.6f));
            }
        }

        // The last layout: spawn white, Secret magenta, first shrines green, middle yellow,
        // final orange, bonus cyan, scenic spots grey, and a white line along every chain.
        for (int i = 0; i < markPoints.Count; i++)
        {
            Gizmos.color = markColors[i];
            Gizmos.DrawSphere(markPoints[i] + Vector3.up * 2f, 1.5f);
        }

        Gizmos.color = Color.white;
        for (int i = 0; i + 1 < linkPoints.Count; i += 2)
        {
            Gizmos.DrawLine(linkPoints[i] + Vector3.up * 2f, linkPoints[i + 1] + Vector3.up * 2f);
        }
    }

    // South-west corner of the plan's grid at the generator's height, centered on this object.
    private Vector3 GridOrigin()
    {
        return transform.position + new Vector3(-plan.Width * cellSize * 0.5f, 0f,
                                                -plan.Height * cellSize * 0.5f);
    }

    // The grid origin lifted a little, so the gizmos sit above the floor.
    private Vector3 PlanOrigin()
    {
        return GridOrigin() + Vector3.up * 0.2f;
    }

    // The grid corner at column x and row y.
    private Vector3 CornerPoint(Vector3 origin, int x, int y)
    {
        return origin + new Vector3(x * cellSize, 0f, y * cellSize);
    }

    // The three levels: a small flat first map with one chain, then larger maps with terraces.
    private static LevelSettings[] DefaultLevels()
    {
        return new[]
        {
            new LevelSettings("Level 1", 100f, 1, 25, 12, 15, 16, 1, 5, 1, 1, 3, 2, 8, 3, true, true),
            new LevelSettings("Level 2", 200f, 2, 60, 28, 35, 32, 2, 8, 2, 2, 6, 3, 16, 6, true, true),
            new LevelSettings("Level 3", 300f, 3, 110, 50, 60, 40, 3, 8, 2, 3, 8, 4, 24, 8, true, true),
            new LevelSettings("Level 4", 350f, 4, 170, 75, 90, 52, 4, 8, 3, 4, 10, 4, 32, 10, true, true),
            new LevelSettings("Level 5", 400f, 5, 240, 105, 125, 64, 5, 8, 3, 5, 12, 5, 40, 12, true, true)
        };
    }

    // The starting style table: your six boundary types with the weights and split levels
    // from the ideation images. Prefabs are assigned in the inspector.
    private static BoundaryStyle[] DefaultStyles()
    {
        return new[]
        {
            Layered(new BoundaryStyle("Cliffs and ridges", 3f, 1, 1, 16.1f, 4f, 1.5f, 2.5f, 0f, false), 3),
            Layered(new BoundaryStyle("Ravines", -3f, 1, 1, 16.1f, 5f, 0.8f, 1.2f, 2.5f, false), 1),
            new BoundaryStyle("Dense woodland", 0f, 1, 2, 22.6f, 2.5f, 0.9f, 1.3f, 0f, false),
            new BoundaryStyle("Thick vegetation", 0f, 3, 3, 12.9f, 2.5f, 0.7f, 1.1f, 0f, false),
            Layered(new BoundaryStyle("Fallen trees and roots", 0f, 3, 99, 16.1f, 3f, 0.5f, 0.9f, 0f, false), 2),
            new BoundaryStyle("Ancient ruins", 0f, 4, 99, 16.1f, 4f, 0.9f, 1.1f, 0f, true)
        };
    }

    // Sets the floor layer of a default style and returns it, so the defaults stay one list.
    private static BoundaryStyle Layered(BoundaryStyle style, int layer)
    {
        style.groundLayer = layer;
        return style;
    }

    // Default floor tint by height: cooler and darker low down, plain in the middle, warmer
    // and lighter high up.
    private static Gradient DefaultHeightTint()
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.72f, 0.78f, 0.82f), 0f),
                new GradientColorKey(Color.white, 0.25f),
                new GradientColorKey(new Color(1f, 0.95f, 0.82f), 1f)
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return gradient;
    }

    // Splits every wall run into its closed stretches, picks one style per run and the edge
    // style for the four map edges, and keeps the stretches that change the ground height.
    private void CollectStretches()
    {
        Vector3 origin = GridOrigin();
        runStyles = new BoundaryStyle[plan.Runs.Count];
        for (int r = 0; r < plan.Runs.Count; r++)
        {
            MapPlan.WallRun run = plan.Runs[r];
            BoundaryStyle style = PickStyle(run.Level);
            runStyles[r] = style;
            int i = 0;
            while (i < run.Length)
            {
                if (run.Open[i])
                {
                    i++;
                    continue;
                }

                int first = i;
                while (i < run.Length && !run.Open[i])
                {
                    i++;
                }

                Vector3 a = run.Horizontal ? CornerPoint(origin, run.Start + first, run.Line)
                                           : CornerPoint(origin, run.Line, run.Start + first);
                Vector3 b = run.Horizontal ? CornerPoint(origin, run.Start + i, run.Line)
                                           : CornerPoint(origin, run.Line, run.Start + i);
                AddStretch(a, b, style, true);
            }
        }

        Vector3 east = new Vector3(plan.Width * cellSize, 0f, 0f);
        Vector3 north = new Vector3(0f, 0f, plan.Height * cellSize);
        AddStretch(origin, origin + east, perimeterStyle, false);
        AddStretch(origin + east, origin + east + north, perimeterStyle, false);
        AddStretch(origin + east + north, origin + north, perimeterStyle, false);
        AddStretch(origin + north, origin, perimeterStyle, false);
    }

    // With terraces on, a cliff run raises a whole side instead of a ridge, so its stretch
    // does not change the ground height. Ravines and the map edge keep their shape.
    private void AddStretch(Vector3 a, Vector3 b, BoundaryStyle style, bool fromRun)
    {
        Stretch stretch = new Stretch(a, b, style);
        stretches.Add(stretch);
        if (style == null || Mathf.Abs(style.heightOffset) <= 0.01f)
        {
            return;
        }

        if (terraces && fromRun && style.heightOffset > 0f)
        {
            return;
        }

        heightStretches.Add(stretch);
    }

    // A random style allowed on the level, by weight, or null when none is allowed.
    private BoundaryStyle PickStyle(int level)
    {
        float total = 0f;
        for (int i = 0; i < boundaryStyles.Length; i++)
        {
            if (StyleAllowed(boundaryStyles[i], level))
            {
                total += boundaryStyles[i].weight;
            }
        }

        if (total <= 0f)
        {
            return null;
        }

        float roll = RandomRange(0f, total);
        BoundaryStyle last = null;
        for (int i = 0; i < boundaryStyles.Length; i++)
        {
            if (!StyleAllowed(boundaryStyles[i], level))
            {
                continue;
            }

            last = boundaryStyles[i];
            roll -= last.weight;
            if (roll <= 0f)
            {
                return last;
            }
        }

        return last;
    }

    // A style may be used on a split level when it has weight, the level is in its range, and
    // it is not a cliff while the current level has cliffs off.
    private bool StyleAllowed(BoundaryStyle style, int level)
    {
        return style != null && style.weight > 0f && level >= style.minLevel && level <= style.maxLevel
               && (cliffs || style.heightOffset <= 0f);
    }

    // Builds the floor as square mesh chunks over the plan's area. Every vertex takes its
    // height from GroundHeight, its floor layer weights from the nearby walls (vertex colors)
    // and its height tint (UV2), and each chunk has a MeshCollider for the player and the bake.
    private void BuildGround()
    {
        if (groundMaterial == null)
        {
            Debug.LogWarning("WorldGenerator has no Ground Material, so the floor is drawn pink.", this);
        }

        Transform ground = NewChild("Ground");
        Vector3 origin = GridOrigin();
        float width = plan.Width * cellSize;
        float depth = plan.Height * cellSize;
        BuildLayerWeights(origin, width, depth);

        for (float z = 0f; z < depth - 0.01f; z += chunkSize)
        {
            for (float x = 0f; x < width - 0.01f; x += chunkSize)
            {
                BuildChunk(origin + new Vector3(x, 0f, z), Mathf.Min(chunkSize, width - x),
                           Mathf.Min(chunkSize, depth - z), ground);
            }
        }

        layerWeights = null;
    }

    // Fills the layer grid: every wall with a floor layer above 0 paints its layer onto the
    // grid points within groundBlendWidth, full at the wall and fading smoothly to nothing.
    // Only the points near each wall are visited, so it stays fast on big maps.
    private void BuildLayerWeights(Vector3 origin, float width, float depth)
    {
        layerOrigin = origin;
        layerColumns = Mathf.RoundToInt(width / vertexSpacing) + 1;
        layerRows = Mathf.RoundToInt(depth / vertexSpacing) + 1;
        int count = layerColumns * layerRows;

        layerWeights = new float[GroundLayers][];
        for (int layer = 1; layer < GroundLayers; layer++)
        {
            layerWeights[layer] = new float[count];
        }

        if (groundBlendWidth <= 0f)
        {
            return;
        }

        for (int i = 0; i < stretches.Count; i++)
        {
            Stretch stretch = stretches[i];
            int layer = stretch.style != null ? Mathf.Clamp(stretch.style.groundLayer, 0, GroundLayers - 1) : 0;
            if (layer == 0)
            {
                continue;
            }

            PaintLayer(layerWeights[layer], stretch);
        }
    }

    // Raises the layer's weight at the grid points around one wall stretch.
    private void PaintLayer(float[] weights, Stretch stretch)
    {
        Vector2 a = new Vector2(stretch.a.x, stretch.a.z);
        Vector2 b = new Vector2(stretch.b.x, stretch.b.z);
        int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - groundBlendWidth - layerOrigin.x) / vertexSpacing));
        int x1 = Mathf.Min(layerColumns - 1,
                           Mathf.CeilToInt((Mathf.Max(a.x, b.x) + groundBlendWidth - layerOrigin.x) / vertexSpacing));
        int z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - groundBlendWidth - layerOrigin.z) / vertexSpacing));
        int z1 = Mathf.Min(layerRows - 1,
                           Mathf.CeilToInt((Mathf.Max(a.y, b.y) + groundBlendWidth - layerOrigin.z) / vertexSpacing));

        for (int z = z0; z <= z1; z++)
        {
            for (int x = x0; x <= x1; x++)
            {
                Vector2 point = new Vector2(layerOrigin.x + x * vertexSpacing, layerOrigin.z + z * vertexSpacing);
                float distance = DistanceToSegment(point, a, b);
                if (distance >= groundBlendWidth)
                {
                    continue;
                }

                float weight = 1f - Mathf.SmoothStep(0f, 1f, distance / groundBlendWidth);
                int index = z * layerColumns + x;
                if (weight > weights[index])
                {
                    weights[index] = weight;
                }
            }
        }
    }

    // The floor layer weights at a world point as a vertex color: G, B and A are layers 1 to 3,
    // R is the base layer and takes what is left. Overlapping layers are scaled to sum to one.
    private Color LayerColor(float worldX, float worldZ)
    {
        if (layerWeights == null)
        {
            return new Color(1f, 0f, 0f, 0f);
        }

        int x = Mathf.Clamp(Mathf.RoundToInt((worldX - layerOrigin.x) / vertexSpacing), 0, layerColumns - 1);
        int z = Mathf.Clamp(Mathf.RoundToInt((worldZ - layerOrigin.z) / vertexSpacing), 0, layerRows - 1);
        int index = z * layerColumns + x;
        float ravine = layerWeights[1][index];
        float corrupted = layerWeights[2][index];
        float rock = layerWeights[3][index];

        float sum = ravine + corrupted + rock;
        if (sum > 1f)
        {
            ravine /= sum;
            corrupted /= sum;
            rock /= sum;
            sum = 1f;
        }

        return new Color(1f - sum, ravine, corrupted, rock);
    }

    // The floor tint for a height, from the height gradient, as a UV2 value.
    private Vector4 HeightTint(float height)
    {
        Color tint = heightTint != null
            ? heightTint.Evaluate(Mathf.InverseLerp(tintLowHeight, tintHighHeight, height))
            : Color.white;
        return new Vector4(tint.r, tint.g, tint.b, 1f);
    }

    // Builds one mesh with a flat water strip along every ravine stretch, waterLevel below the
    // lower bank and as wide as the ravine, so water fills only the ravines. It has no collider,
    // so it never changes the NavMesh or stops the player.
    private void BuildWater()
    {
        if (waterMaterial == null)
        {
            return;
        }

        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        // A little wider than the ravine, so the edges always tuck under the banks.
        float halfWidth = crestHalfWidth + slopeWidth + 0.5f;

        for (int i = 0; i < heightStretches.Count; i++)
        {
            Stretch stretch = heightStretches[i];
            Vector3 along = stretch.b - stretch.a;
            float length = along.magnitude;
            if (stretch.style.heightOffset >= 0f || length < 0.01f)
            {
                continue;
            }

            TerraceRange(stretch, out float low, out float high);
            Vector3 direction = along / length;
            Vector3 side = new Vector3(-direction.z, 0f, direction.x) * halfWidth;
            float startReach = WaterEndReach(stretch.a, -direction, low, halfWidth);
            float endReach = WaterEndReach(stretch.b, direction, low, halfWidth);
            Vector3 start = stretch.a - direction * startReach - transform.position;
            Vector3 end = stretch.b + direction * endReach - transform.position;
            start.y = low + waterLevel;
            end.y = low + waterLevel;
            length += startReach + endReach;

            int first = vertices.Count;
            vertices.Add(start - side);
            vertices.Add(start + side);
            vertices.Add(end + side);
            vertices.Add(end - side);
            uvs.Add(new Vector2(0f, 0f));
            uvs.Add(new Vector2(halfWidth * 2f / uvTileSize, 0f));
            uvs.Add(new Vector2(halfWidth * 2f / uvTileSize, length / uvTileSize));
            uvs.Add(new Vector2(0f, length / uvTileSize));

            // Two triangles that face up: clockwise when seen from above.
            bool facesUp = Vector3.Cross(vertices[first + 1] - vertices[first],
                                         vertices[first + 2] - vertices[first]).y > 0f;
            int b = facesUp ? 1 : 3;
            int d = facesUp ? 3 : 1;
            triangles.Add(first);
            triangles.Add(first + b);
            triangles.Add(first + 2);
            triangles.Add(first);
            triangles.Add(first + 2);
            triangles.Add(first + d);
        }

        if (vertices.Count == 0)
        {
            return;
        }

        Mesh mesh = new Mesh();
        mesh.name = "Water";
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        groundMeshes.Add(mesh);

        GameObject water = new GameObject("WaterStrips");
        water.transform.SetParent(NewChild("Water"), false);
        water.transform.position = transform.position;
        water.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer surface = water.AddComponent<MeshRenderer>();
        surface.sharedMaterial = waterMaterial;
        surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // How far a water strip reaches past a ravine end, where the channel still rounds off:
    // reach, or nothing when the ground there is a lower terrace and the water would float.
    private float WaterEndReach(Vector3 end, Vector3 outward, float bank, float reach)
    {
        Vector3 point = end + outward * reach;
        return TerraceHeight(point.x, point.z) < bank - 0.01f ? 0f : reach;
    }

    private void BuildChunk(Vector3 corner, float sizeX, float sizeZ, Transform parent)
    {
        // At most 250 steps per side, so a chunk stays under the 65k vertex limit.
        int stepsX = Mathf.Clamp(Mathf.RoundToInt(sizeX / vertexSpacing), 1, 250);
        int stepsZ = Mathf.Clamp(Mathf.RoundToInt(sizeZ / vertexSpacing), 1, 250);
        Vector3[] vertices = new Vector3[(stepsX + 1) * (stepsZ + 1)];
        Vector2[] uvs = new Vector2[vertices.Length];
        Color[] colors = new Color[vertices.Length];
        List<Vector4> tints = new List<Vector4>(vertices.Length);
        int[] triangles = new int[stepsX * stepsZ * 6];

        for (int z = 0; z <= stepsZ; z++)
        {
            for (int x = 0; x <= stepsX; x++)
            {
                float localX = x * sizeX / stepsX;
                float localZ = z * sizeZ / stepsZ;
                float worldX = corner.x + localX;
                float worldZ = corner.z + localZ;
                int index = z * (stepsX + 1) + x;
                float height = GroundHeight(worldX, worldZ);
                vertices[index] = new Vector3(localX, height, localZ);
                uvs[index] = new Vector2(worldX, worldZ) / uvTileSize;
                colors[index] = LayerColor(worldX, worldZ);
                tints.Add(HeightTint(height));
            }
        }

        // Two clockwise triangles per square, seen from above.
        int t = 0;
        for (int z = 0; z < stepsZ; z++)
        {
            for (int x = 0; x < stepsX; x++)
            {
                int index = z * (stepsX + 1) + x;
                triangles[t++] = index;
                triangles[t++] = index + stepsX + 1;
                triangles[t++] = index + 1;
                triangles[t++] = index + 1;
                triangles[t++] = index + stepsX + 1;
                triangles[t++] = index + stepsX + 2;
            }
        }

        Mesh mesh = new Mesh();
        mesh.name = "GroundChunk";
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.SetUVs(2, tints);
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        groundMeshes.Add(mesh);

        GameObject chunk = new GameObject("GroundChunk");
        chunk.transform.SetParent(parent, false);
        chunk.transform.position = corner;
        chunk.AddComponent<MeshFilter>().sharedMesh = mesh;
        chunk.AddComponent<MeshRenderer>().sharedMaterial = groundMaterial;
        chunk.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    private void BuildStretches()
    {
        Transform parent = NewChild("Boundaries");
        int props = 0;
        for (int i = 0; i < stretches.Count; i++)
        {
            props += BuildStretch(stretches[i], parent);
        }

        Debug.Log("WorldGenerator built " + stretches.Count + " wall stretches with " + props + " props.", this);
    }

    // Builds one stretch: an invisible blocker along it, reserved spots so nothing else lands
    // inside it, and the style's props. Returns the number of props placed.
    private int BuildStretch(Stretch stretch, Transform parent)
    {
        Vector3 along = stretch.b - stretch.a;
        float length = along.magnitude;
        if (length < 0.01f)
        {
            return 0;
        }

        Vector3 direction = along / length;
        Vector3 side = new Vector3(-direction.z, 0f, direction.x);

        // The blocker is a little longer than the stretch, so walls meeting at a corner leave no gap.
        // It also spans from the lower to the higher terrace on either side.
        TerraceRange(stretch, out float low, out float high);
        GameObject blocker = new GameObject("Blocker");
        blocker.transform.SetParent(parent, false);
        blocker.transform.SetPositionAndRotation((stretch.a + stretch.b) * 0.5f + Vector3.up * ((low + high) * 0.5f),
                                                 Quaternion.LookRotation(direction));
        blocker.AddComponent<BoxCollider>().size =
            new Vector3(blockerThickness, blockerHeight * 2f + (high - low), length + blockerThickness);

        BoundaryStyle style = stretch.style;
        float reserve = WallReserveRadius;
        if (style != null && Mathf.Abs(style.heightOffset) > 0.01f)
        {
            reserve = Mathf.Max(reserve, crestHalfWidth + slopeWidth + 0.5f);
        }

        int marks = Mathf.Max(1, Mathf.CeilToInt(length / reserve));
        for (int k = 0; k <= marks; k++)
        {
            Reserve(stretch.a + along * ((float)k / marks), reserve);
        }

        if (style == null || style.prefabs == null || style.prefabs.Length == 0)
        {
            return 0;
        }

        int count = Mathf.Max(1, Mathf.RoundToInt(length / style.spacing));
        int placed = 0;
        for (int k = 0; k < count; k++)
        {
            GameObject prefab = Pick(style.prefabs);
            if (prefab == null)
            {
                continue;
            }

            float sideways = RandomRange(-style.sideJitter, style.sideJitter);
            if (style.rimOffset > 0f)
            {
                sideways += (k % 2 == 0 ? 1f : -1f) * style.rimOffset;
            }

            Vector3 position = stretch.a + along * ((k + RandomRange(0.25f, 0.75f)) / count) + side * sideways;
            SpawnStyleProp(prefab, style, position, direction, parent);
            placed++;
        }

        // A ravine also gets a prop on each bank at both of its ends, so it never ends bare.
        if (style.heightOffset < 0f)
        {
            float rim = Mathf.Max(style.rimOffset, crestHalfWidth + slopeWidth);
            for (int end = 0; end < 2; end++)
            {
                Vector3 point = end == 0 ? stretch.a : stretch.b;
                for (int bank = -1; bank <= 1; bank += 2)
                {
                    GameObject prefab = Pick(style.prefabs);
                    if (prefab != null)
                    {
                        SpawnStyleProp(prefab, style, point + side * (bank * rim), direction, parent);
                        placed++;
                    }
                }
            }
        }

        return placed;
    }

    // Places one boundary prop on the ground at a point, turned at random or along the run as
    // the style says, and scaled by the style's range.
    private void SpawnStyleProp(GameObject prefab, BoundaryStyle style, Vector3 position, Vector3 direction,
                                Transform parent)
    {
        position.y = transform.position.y + GroundHeight(position.x, position.z);

        Quaternion rotation = RandomYaw();
        if (style.alignToRun)
        {
            rotation = Quaternion.LookRotation(direction)
                       * Quaternion.Euler(0f, style.alignYawOffset + rng.Next(2) * 180f, 0f);
        }

        GameObject prop = Instantiate(prefab, position, rotation, parent);
        prop.transform.localScale *= RandomRange(style.minScale, style.maxScale);
    }

    // Height of the ground above the generator at a point: the terrace height plus the
    // shape of the walls with a height offset.
    private float GroundHeight(float x, float z)
    {
        return TerraceHeight(x, z) + StretchHeight(x, z);
    }

    // Each stretch with a height offset keeps the full offset near its line and fades to
    // zero across slopeWidth. The highest cliff and the deepest ravine at a point are added.
    private float StretchHeight(float x, float z)
    {
        Vector2 point = new Vector2(x, z);
        float reach = crestHalfWidth + slopeWidth;
        float raise = 0f;
        float lower = 0f;

        for (int i = 0; i < heightStretches.Count; i++)
        {
            Stretch stretch = heightStretches[i];
            float distance = DistanceToSegment(point, new Vector2(stretch.a.x, stretch.a.z),
                                               new Vector2(stretch.b.x, stretch.b.z));
            if (distance >= reach)
            {
                continue;
            }

            float share = distance <= crestHalfWidth ? 1f : 1f - (distance - crestHalfWidth) / slopeWidth;
            float height = stretch.style.heightOffset * share;
            if (height > raise)
            {
                raise = height;
            }
            else if (height < lower)
            {
                lower = height;
            }
        }

        return raise + lower;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
        return Vector2.Distance(point, a + ab * t);
    }

    // An empty object under the level root, to group generated objects.
    private Transform NewChild(string childName)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(levelRoot, false);
        return child.transform;
    }

    private bool ReferencesReady()
    {
        if (player != null && gameManager != null && surface != null
            && normalShrinePrefab != null && secretShrinePrefab != null)
            return true;

        Debug.LogError("WorldGenerator needs the player, the GameManager, the NavMeshSurface " +
                       "and both shrine prefabs.", this);
        return false;
    }

    // Removes the previous attempt and makes two new switched-off roots. An old root is
    // switched off before it is destroyed, because Destroy waits until the end of the frame
    // and the next NavMesh bake in this frame must not see its colliders.
    private void ClearLevel()
    {
        RemoveRoot(levelRoot);
        RemoveRoot(creatureRoot);
        taken.Clear();
        placedShrines.Clear();
        stretches.Clear();
        heightStretches.Clear();
        for (int i = 0; i < groundMeshes.Count; i++)
        {
            Destroy(groundMeshes[i]);
        }

        groundMeshes.Clear();
        usedCells.Clear();
        shrineCells.Clear();
        scenicPositions.Clear();
        roomRoles = null;
        lairRooms.Clear();
        guardedRooms.Clear();
        hiddenRooms.Clear();
        scatterCells.Clear();
        woodlandCells.Clear();
        markPoints.Clear();
        markColors.Clear();
        linkPoints.Clear();
        levelRoot = NewRoot("Level");
        creatureRoot = NewRoot("Creatures");
    }

    private static void RemoveRoot(Transform root)
    {
        if (root == null)
            return;

        root.gameObject.SetActive(false);
        Destroy(root.gameObject);
    }

    private Transform NewRoot(string rootName)
    {
        GameObject root = new GameObject(rootName);
        root.SetActive(false);
        root.transform.SetParent(transform, false);
        return root.transform;
    }

    // Places everything that never moves, then switches it on. Returns false, and leaves
    // the level switched off, when a shrine found no free spot.
    private bool BuildLevel()
    {
        CollectStretches();
        ComputeTerraces();
        BuildGround();
        BuildWater();
        BuildStretches();
        if (addWalls)
        {
            BuildWalls(mapSize * 0.5f);
        }

        PlaceSpawn();
        if (!PlaceShrines())
            return false;

        PlaceScenicSpots();
        AssignRoomRoles();
        PlaceFlowers();
        ScatterInRooms(treePrefabs, trees, treeSpacing);
        ScatterInRooms(stonePrefabs, stones, stoneSpacing);
        ScatterInRooms(bushPrefabs, bushes, bushSpacing);
        ScatterInRooms(fruitPrefab, pilgrims + monks + extraFruit, smallSpacing);
        levelRoot.gameObject.SetActive(true);
        return true;
    }

    // Gives every region a height: its parent's height plus the raise of the wall that split
    // the parent, on the child picked at random to be raised. Only styles with a positive
    // height offset (cliffs) raise, and no region climbs above maxTerraceHeight. Cells take
    // their room's height. Then records a ramp for every open edge between two heights.
    // Does nothing while terraces are off, so the layout of a seed stays the same then.
    private void ComputeTerraces()
    {
        cellTerrace = null;
        cellRamps = null;
        if (!terraces)
        {
            return;
        }

        float[] regionHeight = new float[plan.Regions.Count];
        bool[] raiseFirst = new bool[plan.Regions.Count];
        for (int i = 0; i < plan.Regions.Count; i++)
        {
            MapPlan.Region region = plan.Regions[i];
            if (region.Parent < 0)
            {
                continue;
            }

            // The first child starts at its parent's corner and always comes first in the list.
            MapPlan.Region parent = plan.Regions[region.Parent];
            bool first = region.X == parent.X && region.Y == parent.Y;
            if (first)
            {
                raiseFirst[parent.Index] = rng.Next(2) == 0;
            }

            float raise = first == raiseFirst[parent.Index] ? SplitRaise(parent) : 0f;
            regionHeight[i] = Mathf.Min(maxTerraceHeight, regionHeight[parent.Index] + raise);
        }

        LimitOpeningRise(regionHeight);
        cellTerrace = new float[plan.CellCount];
        for (int cell = 0; cell < plan.CellCount; cell++)
        {
            cellTerrace[cell] = regionHeight[plan.RoomOf(cell)];
        }

        CollectRamps();
    }

    // Lowers rooms until no opening joins two rooms more than maxOpeningRise apart. Heights
    // only go down, so the loop ends; a lowered room is checked again against its neighbours.
    private void LimitOpeningRise(float[] roomHeight)
    {
        List<Vector2Int> pairs = new List<Vector2Int>();
        for (int cell = 0; cell < plan.CellCount; cell++)
        {
            for (int direction = 0; direction < 2; direction++)
            {
                int next = plan.Neighbor(cell, direction);
                if (next >= 0 && plan.RoomOf(next) != plan.RoomOf(cell))
                {
                    pairs.Add(new Vector2Int(plan.RoomOf(cell), plan.RoomOf(next)));
                }
            }
        }

        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = 0; i < pairs.Count; i++)
            {
                int a = pairs[i].x;
                int b = pairs[i].y;
                if (roomHeight[a] > roomHeight[b] + maxOpeningRise + 0.01f)
                {
                    roomHeight[a] = roomHeight[b] + maxOpeningRise;
                    changed = true;
                }
                else if (roomHeight[b] > roomHeight[a] + maxOpeningRise + 0.01f)
                {
                    roomHeight[b] = roomHeight[a] + maxOpeningRise;
                    changed = true;
                }
            }
        }
    }

    // The raise of the wall run that split this region: the run one level deeper that lies
    // across the region's full width or height.
    private float SplitRaise(MapPlan.Region parent)
    {
        for (int r = 0; r < plan.Runs.Count; r++)
        {
            MapPlan.WallRun run = plan.Runs[r];
            if (run.Level != parent.Level + 1)
            {
                continue;
            }

            bool splitsParent = run.Horizontal
                ? run.Start == parent.X && run.Length == parent.Width
                  && run.Line > parent.Y && run.Line < parent.Y + parent.Height
                : run.Start == parent.Y && run.Length == parent.Height
                  && run.Line > parent.X && run.Line < parent.X + parent.Width;
            if (splitsParent)
            {
                BoundaryStyle style = runStyles[r];
                return style != null && style.heightOffset > 0f ? style.heightOffset : 0f;
            }
        }

        return 0f;
    }

    // One ramp for every open east or north edge between two cells of different heights,
    // listed under both cells.
    private void CollectRamps()
    {
        cellRamps = new List<Ramp>[plan.CellCount];
        Vector3 origin = GridOrigin();
        for (int cell = 0; cell < plan.CellCount; cell++)
        {
            for (int direction = 0; direction < 2; direction++)
            {
                int next = plan.Neighbor(cell, direction);
                if (next < 0 || Mathf.Abs(cellTerrace[cell] - cellTerrace[next]) < 0.01f)
                {
                    continue;
                }

                int x = plan.CellX(cell);
                int y = plan.CellY(cell);
                float rise = Mathf.Abs(cellTerrace[next] - cellTerrace[cell]);

                Ramp ramp;
                ramp.crossesX = direction == 0;
                ramp.line = ramp.crossesX ? origin.x + (x + 1) * cellSize : origin.z + (y + 1) * cellSize;
                ramp.from = ramp.crossesX ? origin.z + y * cellSize : origin.x + x * cellSize;
                ramp.to = ramp.from + cellSize;
                ramp.before = cellTerrace[cell];
                ramp.after = cellTerrace[next];
                ramp.half = Mathf.Min(cellSize * 0.45f, 0.5f * Mathf.Max(rampLength, rise * rampRunPerRise));

                AddRamp(cell, ramp);
                AddRamp(next, ramp);
            }
        }
    }

    private void AddRamp(int cell, Ramp ramp)
    {
        if (cellRamps[cell] == null)
        {
            cellRamps[cell] = new List<Ramp>(2);
        }

        cellRamps[cell].Add(ramp);
    }

    // The terrace height at a point: inside a ramp the height along the ramp, otherwise the
    // height of the cell under the point (points outside the plan use the nearest cell).
    private float TerraceHeight(float x, float z)
    {
        if (cellTerrace == null)
        {
            return 0f;
        }

        Vector3 local = new Vector3(x, 0f, z) - GridOrigin();
        int cellX = Mathf.Clamp(Mathf.FloorToInt(local.x / cellSize), 0, plan.Width - 1);
        int cellY = Mathf.Clamp(Mathf.FloorToInt(local.z / cellSize), 0, plan.Height - 1);
        int cell = plan.Index(cellX, cellY);

        List<Ramp> touching = cellRamps[cell];
        if (touching != null)
        {
            for (int i = 0; i < touching.Count; i++)
            {
                Ramp ramp = touching[i];
                float across = (ramp.crossesX ? x : z) - ramp.line;
                float along = ramp.crossesX ? z : x;
                if (along < ramp.from || along > ramp.to || Mathf.Abs(across) > ramp.half)
                {
                    continue;
                }

                return Mathf.Lerp(ramp.before, ramp.after, (across + ramp.half) / (2f * ramp.half));
            }
        }

        return cellTerrace[cell];
    }

    // The lowest and highest terrace height next to a stretch, sampled on both sides along it.
    // Both are 0 while terraces are off.
    private void TerraceRange(Stretch stretch, out float low, out float high)
    {
        low = 0f;
        high = 0f;
        if (cellTerrace == null)
        {
            return;
        }

        Vector3 along = stretch.b - stretch.a;
        float length = along.magnitude;
        Vector3 side = length > 0.01f ? new Vector3(-along.z, 0f, along.x) / length * (cellSize * 0.25f)
                                      : Vector3.zero;
        int samples = Mathf.Max(1, Mathf.CeilToInt(length / (cellSize * 0.5f)));
        low = float.MaxValue;
        high = float.MinValue;
        for (int k = 0; k <= samples; k++)
        {
            Vector3 point = stretch.a + along * ((float)k / samples);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 sample = point + side * s;
                float height = TerraceHeight(sample.x, sample.z);
                low = Mathf.Min(low, height);
                high = Mathf.Max(high, height);
            }
        }
    }

    // Four invisible box colliders just outside the map edges, tall enough for the highest
    // terrace.
    private void BuildWalls(float half)
    {
        GameObject walls = new GameObject("Walls");
        walls.transform.SetParent(levelRoot, false);

        float height = WallHeight + (terraces ? maxTerraceHeight : 0f);
        float y = height * 0.5f;
        float length = mapSize + 2f;
        AddWall(walls, new Vector3(0f, y, half + 0.5f), new Vector3(length, height, 1f));
        AddWall(walls, new Vector3(0f, y, -half - 0.5f), new Vector3(length, height, 1f));
        AddWall(walls, new Vector3(half + 0.5f, y, 0f), new Vector3(1f, height, length));
        AddWall(walls, new Vector3(-half - 0.5f, y, 0f), new Vector3(1f, height, length));
    }

    private static void AddWall(GameObject owner, Vector3 center, Vector3 size)
    {
        BoxCollider box = owner.AddComponent<BoxCollider>();
        box.center = center;
        box.size = size;
    }

    // The player starts at the centre of a random cell of the plan.
    private void PlaceSpawn()
    {
        spawnCell = rng.Next(plan.CellCount);
        usedCells.Add(spawnCell);
        spawn = CellCenter(spawnCell);
        Reserve(spawn, spawnClearRadius);
        AddMark(spawn, Color.white);
    }

    // Places the Secret, the normal shrines in chains and the bonus shrines on cells of the
    // plan by walking distance (D59). Returns false only when the plan has too few cells.
    private bool PlaceShrines()
    {
        int normalCount = chains * shrinesPerChain;
        if (plan.CellCount < normalCount + 6)
        {
            Debug.LogWarning("WorldGenerator: the plan has too few cells for the shrines.", this);
            return false;
        }

        int[] fromSpawn = plan.Distances(spawnCell);
        int secretCell = PickSecretCell(fromSpawn);
        usedCells.Add(secretCell);
        int[] fromSecret = plan.Distances(secretCell);

        // Each normal shrine goes to the free cell farthest by walking from everything placed
        // so far, the spawn and the Secret included, so the shrines spread evenly.
        int[] nearest = new int[plan.CellCount];
        for (int i = 0; i < nearest.Length; i++)
        {
            nearest[i] = Mathf.Min(fromSpawn[i], fromSecret[i]);
        }

        int[] normals = new int[normalCount];
        int[][] fromNormal = new int[normalCount][];
        for (int i = 0; i < normalCount; i++)
        {
            normals[i] = FarthestFreeCell(nearest);
            usedCells.Add(normals[i]);
            fromNormal[i] = plan.Distances(normals[i]);
            KeepNearest(nearest, fromNormal[i]);
        }

        int[][] order = OrderChains(normals, fromSpawn, fromSecret, fromNormal);

        Shrine secret = SpawnPlannedShrine(secretShrinePrefab, secretCell, Color.magenta);
        secret.Configure(gameManager, 0, null, false);
        secret.name = "Shrine Secret " + CellLabel(secretCell);

        Color middle = Color.yellow;
        Color final = new Color(1f, 0.5f, 0f);
        for (int c = 0; c < chains; c++)
        {
            // From the final shrine back to the first, so each one knows the shrine after it.
            Shrine next = secret;
            for (int k = shrinesPerChain - 1; k >= 0; k--)
            {
                Color mark = k == 0 ? Color.green : (k == shrinesPerChain - 1 ? final : middle);
                Shrine shrine = SpawnPlannedShrine(normalShrinePrefab, normals[order[c][k]], mark);
                // Tier counts the hops to the Secret: the final shrine is 1, the first is shrinesPerChain.
                shrine.Configure(gameManager, shrinesPerChain - k, next, k == 0);
                string role = k == 0 ? "first" : (k == shrinesPerChain - 1 ? "final" : "middle");
                shrine.name = "Shrine C" + (c + 1) + "." + (k + 1) + " " + role + " tier " + (shrinesPerChain - k)
                              + " " + CellLabel(normals[order[c][k]]);
                AddLink(shrine.transform.position, next.transform.position);
                next = shrine;
            }
        }

        PlaceBonusShrines(fromSpawn, fromSecret);
        return true;
    }

    // The Secret's cell: the cell farthest from the spawn inside a dead-end room (one entrance),
    // picked at random among the dead ends at least secretDistanceShare of the farthest one's
    // distance. Without dead-end rooms, the farthest free cell.
    private int PickSecretCell(int[] fromSpawn)
    {
        List<int> candidates = new List<int>();
        int bestDistance = 0;
        int spawnRoom = plan.RoomOf(spawnCell);
        for (int r = 0; r < plan.Rooms.Count; r++)
        {
            MapPlan.Region room = plan.Regions[plan.Rooms[r]];
            if (room.Entrances != 1 || room.Index == spawnRoom)
            {
                continue;
            }

            int cell = FarthestCellInRoom(room, fromSpawn);
            candidates.Add(cell);
            bestDistance = Mathf.Max(bestDistance, fromSpawn[cell]);
        }

        if (candidates.Count == 0)
        {
            return FarthestFreeCell(fromSpawn);
        }

        List<int> far = new List<int>();
        for (int i = 0; i < candidates.Count; i++)
        {
            if (fromSpawn[candidates[i]] >= bestDistance * secretDistanceShare)
            {
                far.Add(candidates[i]);
            }
        }

        return far[rng.Next(far.Count)];
    }

    private int FarthestCellInRoom(MapPlan.Region room, int[] distance)
    {
        int best = plan.Index(room.X, room.Y);
        for (int y = room.Y; y < room.Y + room.Height; y++)
        {
            for (int x = room.X; x < room.X + room.Width; x++)
            {
                int cell = plan.Index(x, y);
                if (distance[cell] > distance[best])
                {
                    best = cell;
                }
            }
        }

        return best;
    }

    // Sorts the normal shrines into tiers by progress p = dS / (dS + dX), lowest first, and
    // links them into chains with the shortest total walk from first to final. Returns
    // order[chain][tierIndex] as indices into normals, tierIndex 0 being the first (active) shrine.
    private int[][] OrderChains(int[] normals, int[] fromSpawn, int[] fromSecret, int[][] fromNormal)
    {
        int count = normals.Length;
        float[] progress = new float[count];
        int[] byProgress = new int[count];
        for (int i = 0; i < count; i++)
        {
            int toSpawn = fromSpawn[normals[i]];
            int toSecret = fromSecret[normals[i]];
            progress[i] = toSpawn + toSecret > 0 ? (float)toSpawn / (toSpawn + toSecret) : 0f;
            byProgress[i] = i;
        }

        System.Array.Sort(byProgress, (a, b) => progress[a].CompareTo(progress[b]));

        int[][] tiers = new int[shrinesPerChain][];
        for (int k = 0; k < shrinesPerChain; k++)
        {
            tiers[k] = new int[chains];
            for (int c = 0; c < chains; c++)
            {
                tiers[k][c] = byProgress[k * chains + c];
            }
        }

        // pick[k] is the ordering used for tier k. Tier 0 keeps the identity ordering.
        List<int[]> perms = Permutations(chains);
        int[] pick = new int[shrinesPerChain];
        long total = 1;
        for (int k = 1; k < shrinesPerChain; k++)
        {
            total *= perms.Count;
        }

        if (total <= MaxChainCombinations)
        {
            long bestCost = long.MaxValue;
            int[] bestPick = new int[shrinesPerChain];
            for (long combo = 0; combo < total; combo++)
            {
                long rest = combo;
                for (int k = 1; k < shrinesPerChain; k++)
                {
                    pick[k] = (int)(rest % perms.Count);
                    rest /= perms.Count;
                }

                long cost = ChainCost(tiers, perms, pick, 1, shrinesPerChain, normals, fromNormal);
                if (cost < bestCost)
                {
                    bestCost = cost;
                    System.Array.Copy(pick, bestPick, shrinesPerChain);
                }
            }

            pick = bestPick;
        }
        else
        {
            for (int k = 1; k < shrinesPerChain; k++)
            {
                long bestCost = long.MaxValue;
                int bestIndex = 0;
                for (int p = 0; p < perms.Count; p++)
                {
                    pick[k] = p;
                    long cost = ChainCost(tiers, perms, pick, k, k + 1, normals, fromNormal);
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        bestIndex = p;
                    }
                }

                pick[k] = bestIndex;
            }
        }

        int[][] order = new int[chains][];
        for (int c = 0; c < chains; c++)
        {
            order[c] = new int[shrinesPerChain];
            for (int k = 0; k < shrinesPerChain; k++)
            {
                order[c][k] = tiers[k][perms[pick[k]][c]];
            }
        }

        return order;
    }

    // Walking distance summed over every chain, for the links from tier fromTier - 1 up to
    // tier toTier - 1.
    private long ChainCost(int[][] tiers, List<int[]> perms, int[] pick, int fromTier, int toTier,
                           int[] normals, int[][] fromNormal)
    {
        long cost = 0;
        for (int c = 0; c < chains; c++)
        {
            for (int k = fromTier; k < toTier; k++)
            {
                int a = tiers[k - 1][perms[pick[k - 1]][c]];
                int b = tiers[k][perms[pick[k]][c]];
                cost += fromNormal[a][normals[b]];
            }
        }

        return cost;
    }

    // Every ordering of 0 to count - 1 in lexicographic order, the identity first.
    private static List<int[]> Permutations(int count)
    {
        List<int[]> result = new List<int[]>();
        int[] current = new int[count];
        for (int k = 0; k < count; k++)
        {
            current[k] = k;
        }

        while (true)
        {
            result.Add((int[])current.Clone());

            int i = count - 2;
            while (i >= 0 && current[i] >= current[i + 1])
            {
                i--;
            }

            if (i < 0)
            {
                return result;
            }

            int j = count - 1;
            while (current[j] <= current[i])
            {
                j--;
            }

            (current[i], current[j]) = (current[j], current[i]);
            System.Array.Reverse(current, i + 1, count - i - 1);
        }
    }

    // Bonus shrines go to the free cells farthest by walking from the spawn, the Secret and
    // each other, so each one is its own excursion (D59). Missing prefabs are skipped.
    private void PlaceBonusShrines(int[] fromSpawn, int[] fromSecret)
    {
        int[] nearest = new int[plan.CellCount];
        for (int i = 0; i < nearest.Length; i++)
        {
            nearest[i] = Mathf.Min(fromSpawn[i], fromSecret[i]);
        }

        Shrine[] prefabs = { bonusSpeedShrinePrefab, bonusVisionShrinePrefab };
        for (int b = 0; b < prefabs.Length; b++)
        {
            if (prefabs[b] == null)
            {
                continue;
            }

            int cell = FarthestFreeCell(nearest);
            usedCells.Add(cell);
            Shrine shrine = SpawnPlannedShrine(prefabs[b], cell, Color.cyan);
            shrine.Configure(gameManager, 0, null, true);
            shrine.name = "Shrine Bonus " + (prefabs[b] == bonusSpeedShrinePrefab ? "Speed " : "Vision ")
              + CellLabel(cell);
            KeepNearest(nearest, plan.Distances(cell));
        }
    }

    // The free cell (not used, reachable) with the highest score, ties broken at random.
    // Returns -1 when no cell is free.
    private int FarthestFreeCell(int[] score)
    {
        int best = -1;
        float bestValue = -1f;
        for (int cell = 0; cell < plan.CellCount; cell++)
        {
            if (usedCells.Contains(cell) || score[cell] < 0)
            {
                continue;
            }

            float value = score[cell] + (float)rng.NextDouble() * 0.5f;
            if (value > bestValue)
            {
                bestValue = value;
                best = cell;
            }
        }

        return best;
    }

    // Lowers each entry of nearest to the matching distance when that is smaller.
    private static void KeepNearest(int[] nearest, int[] distance)
    {
        for (int i = 0; i < nearest.Length; i++)
        {
            if (distance[i] >= 0 && distance[i] < nearest[i])
            {
                nearest[i] = distance[i];
            }
        }
    }

    // A plan cell as "(x, y)" for object names and logs.
    private string CellLabel(int cell)
    {
        return "(" + plan.CellX(cell) + ", " + plan.CellY(cell) + ")";
    }

    // Spawns a shrine at a cell's centre, keeps the spot clear and marks it for the gizmos.
    private Shrine SpawnPlannedShrine(Shrine prefab, int cell, Color mark)
    {
        Vector3 position = CellCenter(cell);
        Reserve(position, shrineSpacing);
        AddMark(position, mark);
        shrineCells.Add(cell);
        return SpawnShrine(prefab, position);
    }

    // World position of a cell's centre, on the ground.
    private Vector3 CellCenter(int cell)
    {
        Vector3 point = GridOrigin() + new Vector3((plan.CellX(cell) + 0.5f) * cellSize, 0f,
                                                   (plan.CellY(cell) + 0.5f) * cellSize);
        point.y = transform.position.y + GroundHeight(point.x, point.z);
        return point;
    }

    // True when one of the cell's open neighbours lies in another room.
    private bool IsDoorway(int cell)
    {
        for (int direction = 0; direction < 4; direction++)
        {
            int next = plan.Neighbor(cell, direction);
            if (next >= 0 && plan.RoomOf(next) != plan.RoomOf(cell))
            {
                return true;
            }
        }

        return false;
    }

    private void AddMark(Vector3 position, Color color)
    {
        markPoints.Add(position);
        markColors.Add(color);
    }

    private void AddLink(Vector3 from, Vector3 to)
    {
        linkPoints.Add(from);
        linkPoints.Add(to);
    }

    private Shrine SpawnShrine(Shrine prefab, Vector3 position)
    {
        Shrine shrine = Instantiate(prefab, position, RandomYaw(), levelRoot);
        placedShrines.Add(shrine);
        return shrine;
    }

    // Marks empty spots that pilgrims walk to and rest at, on doorway cells (next to an opening
    // into another room), each one farthest by walking from everything placed so far.
    private void PlaceScenicSpots()
    {
        int[] nearest = new int[plan.CellCount];
        for (int i = 0; i < nearest.Length; i++)
        {
            nearest[i] = int.MaxValue;
        }

        foreach (int used in usedCells)
        {
            KeepNearest(nearest, plan.Distances(used));
        }

        // Cells that are not doorways score -1, so they are never picked.
        for (int cell = 0; cell < plan.CellCount; cell++)
        {
            if (!IsDoorway(cell))
            {
                nearest[cell] = -1;
            }
        }

        for (int i = 0; i < scenicSpots; i++)
        {
            int cell = FarthestFreeCell(nearest);
            if (cell < 0)
            {
                return;
            }

            usedCells.Add(cell);
            Vector3 position = CellCenter(cell);
            Reserve(position, shrineSpacing);
            AddMark(position, Color.gray);
            scenicPositions.Add(position);

            GameObject spot = new GameObject("ScenicSpot");
            spot.transform.SetParent(levelRoot, false);
            spot.transform.position = position;
            spot.AddComponent<InterestPoint>().Configure(false, 2f);

            KeepNearest(nearest, plan.Distances(cell));
        }
    }

    // Gives every room a role (G4, D59): a room holding a shrine is a sanctuary, lairs lie far from
    // the spawn and from each other, guarded gardens sit one door from a lair, hidden gardens are
    // dead ends, and every other room is woodland. Then collects the cells used for scattering.
    private void AssignRoomRoles()
    {
        roomRoles = new RoomRole[plan.Regions.Count];
        for (int i = 0; i < shrineCells.Count; i++)
        {
            roomRoles[plan.RoomOf(shrineCells[i])] = RoomRole.Sanctuary;
        }

        int spawnRoom = plan.RoomOf(spawnCell);
        PickLairs(spawnRoom, plan.Distances(spawnCell));
        PickGuardedGardens(spawnRoom);
        PickHiddenGardens(spawnRoom);

        for (int cell = 0; cell < plan.CellCount; cell++)
        {
            RoomRole role = roomRoles[plan.RoomOf(cell)];
            if (role == RoomRole.Woodland)
            {
                woodlandCells.Add(cell);
                scatterCells.Add(cell);
            }
            else if (role == RoomRole.GuardedGarden || role == RoomRole.HiddenGarden)
            {
                scatterCells.Add(cell);
            }
        }

        Debug.Log("WorldGenerator rooms: " + plan.Rooms.Count + " in all, " + CountRole(RoomRole.Sanctuary) +
                  " sanctuaries, " + lairRooms.Count + " lairs, " + guardedRooms.Count + " guarded gardens, " +
                  hiddenRooms.Count + " hidden gardens, " + CountRole(RoomRole.Woodland) + " woodland.", this);
    }

    // Lairs are woodland rooms other than the spawn room whose every cell is at least lairMinSteps
    // from the spawn. The first is picked at random, each next one is the farthest by walking
    // from the lairs already chosen.
    private void PickLairs(int spawnRoom, int[] fromSpawn)
    {
        List<int> candidates = new List<int>();
        for (int r = 0; r < plan.Rooms.Count; r++)
        {
            MapPlan.Region room = plan.Regions[plan.Rooms[r]];
            if (room.Index != spawnRoom && roomRoles[room.Index] == RoomRole.Woodland
                && NearestStep(room.Index, fromSpawn) >= lairMinSteps)
            {
                candidates.Add(room.Index);
            }
        }

        int[] nearest = new int[plan.CellCount];
        for (int i = 0; i < nearest.Length; i++)
        {
            nearest[i] = int.MaxValue;
        }

        while (lairRooms.Count < lairs && candidates.Count > 0)
        {
            int pick = 0;
            if (lairRooms.Count == 0)
            {
                pick = rng.Next(candidates.Count);
            }
            else
            {
                float bestValue = -1f;
                for (int i = 0; i < candidates.Count; i++)
                {
                    float value = nearest[CenterCell(candidates[i])] + (float)rng.NextDouble() * 0.5f;
                    if (value > bestValue)
                    {
                        bestValue = value;
                        pick = i;
                    }
                }
            }

            int lair = candidates[pick];
            candidates.RemoveAt(pick);
            roomRoles[lair] = RoomRole.Lair;
            lairRooms.Add(lair);
            KeepNearest(nearest, plan.Distances(CenterCell(lair)));
        }

        if (lairRooms.Count < lairs)
        {
            Debug.LogWarning("WorldGenerator found rooms for only " + lairRooms.Count + " of " + lairs +
                             " lairs at least " + lairMinSteps + " steps from the spawn.", this);
        }
    }

    // Each guarded garden is a woodland room one door from a lair, taking the lairs in turn. When
    // that lair has no such neighbour, the lair itself becomes the garden.
    private void PickGuardedGardens(int spawnRoom)
    {
        if (lairRooms.Count == 0)
        {
            if (guardedGardens > 0)
            {
                Debug.LogWarning("WorldGenerator has no lairs, so there are no guarded gardens.", this);
            }

            return;
        }

        for (int g = 0; g < guardedGardens; g++)
        {
            int lair = lairRooms[g % lairRooms.Count];
            List<int> neighbours = NeighbourRooms(lair);
            for (int i = neighbours.Count - 1; i >= 0; i--)
            {
                if (neighbours[i] == spawnRoom || roomRoles[neighbours[i]] != RoomRole.Woodland)
                {
                    neighbours.RemoveAt(i);
                }
            }

            if (neighbours.Count == 0)
            {
                if (!guardedRooms.Contains(lair))
                {
                    guardedRooms.Add(lair);
                }

                continue;
            }

            int garden = neighbours[rng.Next(neighbours.Count)];
            roomRoles[garden] = RoomRole.GuardedGarden;
            guardedRooms.Add(garden);
        }
    }

    // Hidden gardens are woodland dead-end rooms (one entrance) other than the spawn room, picked
    // at random. The Secret's room is a sanctuary, so it is never one.
    private void PickHiddenGardens(int spawnRoom)
    {
        List<int> candidates = new List<int>();
        for (int r = 0; r < plan.Rooms.Count; r++)
        {
            MapPlan.Region room = plan.Regions[plan.Rooms[r]];
            if (room.Entrances == 1 && room.Index != spawnRoom && roomRoles[room.Index] == RoomRole.Woodland)
            {
                candidates.Add(room.Index);
            }
        }

        while (hiddenRooms.Count < hiddenGardens && candidates.Count > 0)
        {
            int pick = rng.Next(candidates.Count);
            int garden = candidates[pick];
            candidates.RemoveAt(pick);
            roomRoles[garden] = RoomRole.HiddenGarden;
            hiddenRooms.Add(garden);
        }

        if (hiddenRooms.Count < hiddenGardens)
        {
            Debug.LogWarning("WorldGenerator found only " + hiddenRooms.Count + " of " + hiddenGardens +
                             " dead-end rooms for hidden gardens.", this);
        }
    }

    // Puts flower plants into every guarded and hidden garden, the rest into woodland in small
    // clusters, and logs the flower check.
    private void PlaceFlowers()
    {
        if (flowerPlantPrefab == null)
        {
            return;
        }

        int guarded = 0;
        for (int i = 0; i < guardedRooms.Count; i++)
        {
            guarded += PlaceInRoom(flowerPlantPrefab, guardedRooms[i], flowersPerGuardedGarden, smallSpacing,
                                   0f, false, levelRoot);
        }

        int hidden = 0;
        for (int i = 0; i < hiddenRooms.Count; i++)
        {
            hidden += PlaceInRoom(flowerPlantPrefab, hiddenRooms[i], flowersPerHiddenGarden, smallSpacing,
                                  0f, false, levelRoot);
        }

        int ordinary = PlaceFlowerClusters(Mathf.Max(0, flowerPlants - guarded - hidden));
        LogFlowerCheck(guarded, hidden, ordinary);
    }

    // Places count flower plants in woodland: clusters of minClusterSize to maxClusterSize around
    // a random first plant, or a single plant by chance and for the last one or two. Returns the
    // number placed.
    private int PlaceFlowerClusters(int count)
    {
        int placed = 0;
        while (placed < count)
        {
            int left = count - placed;
            int size = 1;
            if (left > 2 && rng.NextDouble() >= singleFlowerChance)
            {
                size = Mathf.Min(rng.Next(minClusterSize, maxClusterSize + 1), left);
            }

            if (!TryPointInCells(woodlandCells, smallSpacing, 0f, false, out Vector3 first))
            {
                Debug.LogWarning("WorldGenerator ran out of woodland room after placing " + placed + " of " +
                                 count + " ordinary flower plants.", this);
                break;
            }

            Spawn(flowerPlantPrefab, first, levelRoot);
            placed++;

            int room = RoomAt(first);
            for (int k = 1; k < size; k++)
            {
                if (TryPointNear(first, 0f, clusterSpread, smallSpacing, room, false, out Vector3 position))
                {
                    Spawn(flowerPlantPrefab, position, levelRoot);
                    placed++;
                }
            }
        }

        return placed;
    }

    // Logs the flower check in the simulator's terms: flowers required by the normal shrines,
    // safe supply (flowers outside guarded gardens), shrines that can be activated with safe
    // flowers only, and guarded flowers still needed. Warns when the safe margin is below
    // minSafeMargin or when all flowers together are too few.
    private void LogFlowerCheck(int guardedPlants, int hiddenPlants, int ordinaryPlants)
    {
        int perShrine = Mathf.Max(1, normalShrinePrefab.FlowersRequired);
        int normalCount = chains * shrinesPerChain;
        int required = normalCount * perShrine;
        int safe = (hiddenPlants + ordinaryPlants) * flowersPerPlant;
        int guardedSupply = guardedPlants * flowersPerPlant;
        int safeShrines = Mathf.Min(normalCount, safe / perShrine);
        int guardedNeeded = Mathf.Max(0, required - safe);
        int margin = safe - required;

        string text = "WorldGenerator flowers: " + (guardedPlants + hiddenPlants + ordinaryPlants) + " plants (" +
                      guardedPlants + " guarded, " + hiddenPlants + " hidden, " + ordinaryPlants +
                      " ordinary), " + required + " required, safe supply " + safe + ", " + safeShrines + "/" +
                      normalCount + " shrines safely activatable, " + guardedNeeded +
                      " guarded flowers needed (" + guardedSupply + " guarded in all), margin " + margin + ".";

        if (safe + guardedSupply < required)
        {
            Debug.LogWarning(text + " There are fewer flowers in all than the shrines need.", this);
        }
        else if (margin < minSafeMargin)
        {
            Debug.LogWarning(text + " The margin is below Min Safe Margin (" + minSafeMargin + ").", this);
        }
        else
        {
            Debug.Log(text, this);
        }
    }

    private void ScatterInRooms(GameObject prefab, int count, float radius)
    {
        if (prefab != null)
        {
            ScatterInRooms(new[] { prefab }, count, radius);
        }
    }

    // Places count copies of random prefabs from the list at free random points in woodland and
    // garden rooms, so sanctuaries and lairs stay open.
    private void ScatterInRooms(GameObject[] prefabs, int count, float radius)
    {
        if (prefabs == null || prefabs.Length == 0)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            if (!TryPointInCells(scatterCells, radius, 0f, false, out Vector3 position))
            {
                Debug.LogWarning("WorldGenerator ran out of room after placing " + i + " of " + count + " " +
                                 prefabs[0].name + ".", this);
                return;
            }

            Spawn(Pick(prefabs), position, levelRoot);
        }
    }

    // Places count copies of the prefab at free random points in the room. Returns the number placed.
    private int PlaceInRoom(GameObject prefab, int room, int count, float radius, float minFromSpawn,
                            bool onNavMesh, Transform parent)
    {
        List<int> cells = CellsOfRoom(room);
        for (int i = 0; i < count; i++)
        {
            if (!TryPointInCells(cells, radius, minFromSpawn, onNavMesh, out Vector3 position))
            {
                Debug.LogWarning("WorldGenerator placed only " + i + " of " + count + " " + prefab.name +
                                 " in room " + room + ".", this);
                return i;
            }

            Spawn(prefab, position, parent);
        }

        return count;
    }

    // Every cell of a room.
    private List<int> CellsOfRoom(int room)
    {
        MapPlan.Region region = plan.Regions[room];
        List<int> cells = new List<int>(region.Width * region.Height);
        for (int y = region.Y; y < region.Y + region.Height; y++)
        {
            for (int x = region.X; x < region.X + region.Width; x++)
            {
                cells.Add(plan.Index(x, y));
            }
        }

        return cells;
    }

    // The smallest walking distance of any cell of the room.
    private int NearestStep(int room, int[] distance)
    {
        List<int> cells = CellsOfRoom(room);
        int best = int.MaxValue;
        for (int i = 0; i < cells.Count; i++)
        {
            if (distance[cells[i]] >= 0 && distance[cells[i]] < best)
            {
                best = distance[cells[i]];
            }
        }

        return best;
    }

    // The cell in the middle of a room.
    private int CenterCell(int room)
    {
        MapPlan.Region region = plan.Regions[room];
        return plan.Index(region.X + region.Width / 2, region.Y + region.Height / 2);
    }

    // The rooms reached through one opening of the room.
    private List<int> NeighbourRooms(int room)
    {
        List<int> result = new List<int>();
        List<int> cells = CellsOfRoom(room);
        for (int i = 0; i < cells.Count; i++)
        {
            for (int direction = 0; direction < 4; direction++)
            {
                int next = plan.Neighbor(cells[i], direction);
                if (next < 0)
                {
                    continue;
                }

                int other = plan.RoomOf(next);
                if (other != room && !result.Contains(other))
                {
                    result.Add(other);
                }
            }
        }

        return result;
    }

    private int CountRole(RoomRole role)
    {
        int count = 0;
        for (int i = 0; i < plan.Rooms.Count; i++)
        {
            if (roomRoles[plan.Rooms[i]] == role)
            {
                count++;
            }
        }

        return count;
    }

    private static Color RoleColor(RoomRole role)
    {
        switch (role)
        {
            case RoomRole.Sanctuary:
                return new Color(0.5f, 0.8f, 1f);
            case RoomRole.Lair:
                return Color.red;
            case RoomRole.GuardedGarden:
                return new Color(1f, 0.5f, 0f);
            case RoomRole.HiddenGarden:
                return new Color(0.6f, 0.3f, 1f);
            default:
                return Color.green;
        }
    }

    // True when the spawn and every shrine stand on the NavMesh. The plan already connects
    // every cell, so a path that is not complete is only logged, with its status, and the
    // layout is kept. On big maps this is usually a long route that hit the path search limit.
    private bool ShrinesReachable()
    {
        if (!NavMesh.SamplePosition(spawn, out NavMeshHit start, NavSampleDistance, NavMesh.AllAreas))
        {
            Debug.Log("WorldGenerator: the spawn point is not on the NavMesh.", this);
            return false;
        }

        NavMeshPath path = new NavMeshPath();
        for (int i = 0; i < placedShrines.Count; i++)
        {
            Shrine shrine = placedShrines[i];
            if (!NavMesh.SamplePosition(shrine.transform.position, out NavMeshHit end, shrineSpacing,
                                        NavMesh.AllAreas))
            {
                Debug.Log("WorldGenerator: " + shrine.name + " at " + shrine.transform.position +
                          " is not on the NavMesh.", this);
                return false;
            }

            NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path);
            if (path.status != NavMeshPathStatus.PathComplete)
            {
                Debug.LogWarning("WorldGenerator: the path search to " + shrine.name + " at " +
                                 shrine.transform.position + " stopped early (" + path.status + ", " +
                                 path.corners.Length + " corners). Long routes can hit the search limit. " +
                                 "The plan connects every cell, so the layout is kept. If this shrine " +
                                 "cannot be walked to in play, look for a NavMesh gap near it.",
                                 shrine);
            }
        }

        return true;
    }

    // Places everything that walks on the NavMesh, after the bake, then switches it on (G4): monks
    // near shrines, pilgrims at scenic spots, squirrel groups in woodland away from lairs, and lions
    // in the lairs and the guarded gardens.
    private void PlaceCreatures()
    {
        PlaceMonks();
        PlacePilgrims();

        if (squirrelPrefab != null)
        {
            SpawnSquirrelGroups();
        }

        if (lionPrefab != null)
        {
            PlaceLions();
        }

        creatureRoot.gameObject.SetActive(true);
    }

    // Each monk starts in the room of a different shrine, in a ring around it, taking the shrines
    // in random order. A monk gives its own bonus clue (D25).
    private void PlaceMonks()
    {
        if (monkPrefab == null || placedShrines.Count == 0)
        {
            return;
        }

        List<int> order = new List<int>();
        for (int i = 0; i < placedShrines.Count; i++)
        {
            order.Insert(rng.Next(order.Count + 1), i);
        }

        float inner = shrineSpacing + characterSpacing + 0.5f;
        for (int i = 0; i < monks; i++)
        {
            Vector3 shrine = placedShrines[order[i % order.Count]].transform.position;
            if (!TryPointNear(shrine, inner, inner + NpcRingWidth, characterSpacing, RoomAt(shrine), true,
                              out Vector3 position))
            {
                Debug.LogWarning("WorldGenerator found no spot for a monk near the shrine at " + shrine + ".", this);
                continue;
            }

            SpawnNpc(monkPrefab, position, i % 2 == 0 ? ItemType.BonusClue1 : ItemType.BonusClue2);
        }
    }

    // Each pilgrim starts in a ring around a scenic spot, taking the spots in turn, or in woodland
    // when there are no scenic spots. A pilgrim gives a clue point.
    private void PlacePilgrims()
    {
        if (pilgrimPrefab == null)
        {
            return;
        }

        float inner = shrineSpacing + characterSpacing + 0.5f;
        for (int i = 0; i < pilgrims; i++)
        {
            ResetClaimCounts();
            bool found;
            Vector3 position;
            if (scenicPositions.Count > 0)
            {
                Vector3 spot = scenicPositions[i % scenicPositions.Count];
                found = TryPointNear(spot, inner, inner + NpcRingWidth, characterSpacing, RoomAt(spot), true,
                                     out position);
            }
            else
            {
                found = TryPointInCells(woodlandCells, characterSpacing, 0f, true, out position);
            }

            if (!found)
            {
                found = TryPointInCells(woodlandCells, characterSpacing, 0f, true, out position);
            }

            if (!found)
            {
                Debug.LogWarning("WorldGenerator found no spot for pilgrim " + (i + 1) + "." + ClaimCounts(), this);
                continue;
            }

            SpawnNpc(pilgrimPrefab, position, ItemType.CluePoint);
        }
    }

    private void SpawnNpc(Npc prefab, Vector3 position, ItemType reward)
    {
        Npc npc = Instantiate(prefab, position, RandomYaw(), creatureRoot);
        npc.Configure(player, reward, gameManager);
    }

    // Places the squirrels in groups of minGroupSize to maxGroupSize, each around its own
    // SquirrelGroup centre in a woodland cell at least squirrelLairSteps from every lair cell.
    private void SpawnSquirrelGroups()
    {
        int[] fromLairs = LairDistances();
        List<int> cells = new List<int>();
        for (int i = 0; i < woodlandCells.Count; i++)
        {
            if (fromLairs[woodlandCells[i]] >= squirrelLairSteps)
            {
                cells.Add(woodlandCells[i]);
            }
        }

        // Only the centre needs free ground; the squirrels spread out around it on the NavMesh.
        float groupRadius = characterSpacing;
        int placed = 0;

        ResetClaimCounts();
        while (placed < squirrels)
        {
            if (!TryPointInCells(cells, groupRadius, 0f, true, out Vector3 center))
            {
                Debug.LogWarning("WorldGenerator placed only " + placed + " of " + squirrels + " squirrels." + ClaimCounts(), this);
                return;
            }

            GameObject groupObject = new GameObject("SquirrelGroup");
            groupObject.transform.SetParent(creatureRoot, false);
            groupObject.transform.position = center;
            SquirrelGroup group = groupObject.AddComponent<SquirrelGroup>();

            int size = Mathf.Min(rng.Next(minGroupSize, maxGroupSize + 1), squirrels - placed);
            for (int i = 0; i < size; i++)
            {
                Vector3 direction = Quaternion.Euler(0f, RandomRange(0f, 360f), 0f) * Vector3.forward;
                Vector3 position = center + direction * RandomRange(0f, groupSpread);
                if (NavMesh.SamplePosition(position, out NavMeshHit hit, NavSampleDistance, NavMesh.AllAreas))
                {
                    position = hit.position;
                }

                GameObject copy = Spawn(squirrelPrefab.gameObject, position, creatureRoot);
                copy.GetComponent<Squirrel>().SetGroup(group);
            }

            placed += size;
        }
    }

    // Walking distance from every cell to the nearest lair cell. int.MaxValue everywhere without lairs.
    private int[] LairDistances()
    {
        int[] nearest = new int[plan.CellCount];
        for (int i = 0; i < nearest.Length; i++)
        {
            nearest[i] = int.MaxValue;
        }

        for (int i = 0; i < lairRooms.Count; i++)
        {
            List<int> cells = CellsOfRoom(lairRooms[i]);
            for (int k = 0; k < cells.Count; k++)
            {
                KeepNearest(nearest, plan.Distances(cells[k]));
            }
        }

        return nearest;
    }

    // lionsPerLair lions in every lair and guardiansPerGarden in every guarded garden, at least
    // lionSafeDistance from the spawn. They keep their own home and wander radius.
    private void PlaceLions()
    {
        int wanted = 0;
        int placed = 0;
        for (int i = 0; i < lairRooms.Count; i++)
        {
            wanted += lionsPerLair;
            placed += PlaceInRoom(lionPrefab.gameObject, lairRooms[i], lionsPerLair, characterSpacing,
                                  lionSafeDistance, true, creatureRoot);
        }

        for (int i = 0; i < guardedRooms.Count; i++)
        {
            wanted += guardiansPerGarden;
            placed += PlaceInRoom(lionPrefab.gameObject, guardedRooms[i], guardiansPerGarden, characterSpacing,
                                  lionSafeDistance, true, creatureRoot);
        }

        Debug.Log("WorldGenerator placed " + placed + " of " + wanted + " lions.", this);
    }

    // Moves the player to the spawn point on the NavMesh and gives the starting clue points.
    private void PlacePlayer()
    {
        Vector3 position = spawn;
        if (NavMesh.SamplePosition(spawn, out NavMeshHit hit, NavSampleDistance, NavMesh.AllAreas))
            position = hit.position;

        player.Movement.TeleportTo(position);

        if (startingClues > 0)
            player.Add(ItemType.CluePoint, startingClues);
    }

    private void OnSquirrelLost(Squirrel squirrel)
    {
        respawnTimes.Add(Time.time + respawnSeconds);
    }

    // Adds one squirrel to the group with the fewest living members, at a NavMesh spot the
    // player cannot see. With no hidden spot found, it tries again later.
    private void RespawnSquirrel()
    {
        if (squirrelPrefab == null || creatureRoot == null || rng == null)
            return;

        SquirrelGroup group = SmallestGroup();
        if (group == null)
            return;

        if (!FindHiddenSpot(group.Center, out Vector3 position))
        {
            respawnTimes.Add(Time.time + respawnSeconds);
            return;
        }

        // Made under the switched-off staging root, so Awake runs only after the move below.
        GameObject copy = Instantiate(squirrelPrefab.gameObject, position, RandomYaw(), stagingRoot);
        GivePlayer(copy);
        copy.GetComponent<Squirrel>().SetGroup(group);
        copy.transform.SetParent(creatureRoot, true);
    }

    private static SquirrelGroup SmallestGroup()
    {
        SquirrelGroup smallest = null;
        IReadOnlyList<SquirrelGroup> groups = SquirrelGroup.Active;
        for (int i = 0; i < groups.Count; i++)
        {
            if (smallest == null || groups[i].LivingCount < smallest.LivingCount)
                smallest = groups[i];
        }

        return smallest;
    }

    // A NavMesh spot beyond the player's vision radius plus respawnMargin, as near to the
    // target as possible. The first half of the tries look near the target, the rest
    // anywhere inside the border.
    private bool FindHiddenSpot(Vector3 near, out Vector3 position)
    {
        float hidden = player.Vision.Value + respawnMargin;
        float bestDistance = float.MaxValue;
        position = near;

        for (int i = 0; i < SearchTries; i++)
        {
            Vector3 candidate;
            if (i < SearchTries / 2)
            {
                Vector3 direction = Quaternion.Euler(0f, RandomRange(0f, 360f), 0f) * Vector3.forward;
                candidate = near + direction * RandomRange(0f, groupSpread * 3f);
            }
            else
            {
                candidate = RandomInnerPoint(characterSpacing);
            }

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, NavSampleDistance, NavMesh.AllAreas))
                continue;

            if (FlatDistance(hit.position, player.transform.position) < hidden)
                continue;

            float distance = FlatDistance(hit.position, near);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                position = hit.position;
            }
        }

        return bestDistance < float.MaxValue;
    }

    // Copies the prefab at the position with a random turn, and gives the copy the player.
    private GameObject Spawn(GameObject prefab, Vector3 position, Transform parent)
    {
        GameObject copy = Instantiate(prefab, position, RandomYaw(), parent);
        GivePlayer(copy);
        return copy;
    }

    private void GivePlayer(GameObject copy)
    {
        foreach (FearSource fear in copy.GetComponentsInChildren<FearSource>(true))
            fear.SetPlayer(player);

        foreach (Animal animal in copy.GetComponentsInChildren<Animal>(true))
            animal.SetPlayer(player);
    }

    // A free random point in a random cell of the list, tried up to SearchTries times. See TryClaim.
    private bool TryPointInCells(List<int> cells, float radius, float minFromSpawn, bool onNavMesh,
                                 out Vector3 position)
    {
        position = transform.position;
        if (cells.Count == 0)
        {
            return false;
        }

        Vector3 origin = GridOrigin();
        // Creatures come last, when free ground is scarce, so they get more tries.
        int tries = onNavMesh ? SearchTries * 4 : SearchTries;
        for (int i = 0; i < tries; i++)
        {
            int cell = cells[rng.Next(cells.Count)];
            Vector3 candidate = origin + new Vector3((plan.CellX(cell) + (float)rng.NextDouble()) * cellSize, 0f,
                                                     (plan.CellY(cell) + (float)rng.NextDouble()) * cellSize);
            if (TryClaim(candidate, radius, minFromSpawn, onNavMesh, out position))
            {
                return true;
            }
        }

        position = transform.position;
        return false;
    }

    // A free point between minDistance and maxDistance from the centre, inside the given room
    // (any room when room is -1), tried up to SearchTries times. See TryClaim.
    private bool TryPointNear(Vector3 center, float minDistance, float maxDistance, float radius, int room,
                              bool onNavMesh, out Vector3 position)
    {
        // Creatures come last, when free ground is scarce, so they get more tries.
        int tries = onNavMesh ? SearchTries * 4 : SearchTries;
        for (int i = 0; i < tries; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, RandomRange(0f, 360f), 0f) * Vector3.forward;
            Vector3 candidate = center + direction * RandomRange(minDistance, maxDistance);
            int cell = CellAt(candidate);
            if (cell < 0 || (room >= 0 && plan.RoomOf(cell) != room))
            {
                continue;
            }

            if (TryClaim(candidate, radius, 0f, onNavMesh, out position))
            {
                return true;
            }
        }

        position = center;
        return false;
    }

    // Checks one candidate: inside the plan, free, at least minFromSpawn from the spawn and, when
    // asked, on the NavMesh. On success it gets the ground height (or the NavMesh point) and the
    // spot is reserved.
    private bool TryClaim(Vector3 candidate, float radius, float minFromSpawn, bool onNavMesh,
                          out Vector3 position)
    {
        position = candidate;

        if (CellAt(candidate) < 0)
        {
            rejectedOutside++;
            return false;
        }

        if (!IsFree(candidate, radius))
        {
            rejectedTaken++;
            return false;
        }

        if (FlatDistance(candidate, spawn) < minFromSpawn)
        {
            rejectedNearSpawn++;
            return false;
        }

        candidate.y = transform.position.y + GroundHeight(candidate.x, candidate.z);
        if (onNavMesh)
        {
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, NavSampleDistance, NavMesh.AllAreas))
            {
                return false;
            }

            candidate = hit.position;
        }

        Reserve(candidate, radius);
        position = candidate;
        return true;
    }

    private void ResetClaimCounts()
    {
        rejectedOutside = 0;
        rejectedTaken = 0;
        rejectedNearSpawn = 0;
        rejectedNoNavMesh = 0;
    }

    // The rejection counts as text, added to placement warnings.
    private string ClaimCounts()
    {
        return " Rejected spots: outside " + rejectedOutside + ", taken " + rejectedTaken + ", near spawn "
               + rejectedNearSpawn + ", no NavMesh " + rejectedNoNavMesh + ".";
    }

    // The plan cell under a world point, or -1 outside the plan.
    private int CellAt(Vector3 point)
    {
        Vector3 local = point - GridOrigin();
        int x = Mathf.FloorToInt(local.x / cellSize);
        int y = Mathf.FloorToInt(local.z / cellSize);
        if (x < 0 || y < 0 || x >= plan.Width || y >= plan.Height)
        {
            return -1;
        }

        return plan.Index(x, y);
    }

    // The room under a world point, or -1 outside the plan.
    private int RoomAt(Vector3 point)
    {
        int cell = CellAt(point);
        return cell < 0 ? -1 : plan.RoomOf(cell);
    }

    // True when the spot keeps both free distances to every taken spot.
    private bool IsFree(Vector3 position, float radius)
    {
        for (int i = 0; i < taken.Count; i++)
        {
            if (FlatDistance(position, taken[i].position) < taken[i].radius + radius)
                return false;
        }

        return true;
    }

    private void Reserve(Vector3 position, float radius)
    {
        taken.Add(new Spot(position, radius));
    }

    // A random point inside the border band, keeping the margin from the band.
    private Vector3 RandomInnerPoint(float margin)
    {
        float reach = mapSize * 0.5f - borderWidth - margin;
        Vector3 point = transform.position + new Vector3(RandomRange(-reach, reach), 0f, RandomRange(-reach, reach));
        point.y = transform.position.y + GroundHeight(point.x, point.z);
        return point;
    }

    private float RandomRange(float min, float max)
    {
        return min + (float)rng.NextDouble() * (max - min);
    }

    private Quaternion RandomYaw()
    {
        return Quaternion.Euler(0f, RandomRange(0f, 360f), 0f);
    }

    private GameObject Pick(GameObject[] prefabs)
    {
        return prefabs[rng.Next(prefabs.Length)];
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }
}