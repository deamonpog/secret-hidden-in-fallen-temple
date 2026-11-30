using System;
using System.Collections.Generic;

/// <summary>
/// The layout of one level in grid cells, made by Recursive Division before anything is built.
/// It keeps the split tree (every region with its bounds, split level and parent), the wall
/// runs with their openings, the rooms (regions that were not split) and the cell graph, and
/// gives walking distances between cells. Cell (0, 0) is the south-west corner, x grows to the
/// east and y to the north. The same settings and seed always give the same plan.
/// </summary>
public class MapPlan
{
    /// <summary>One region of the split tree. Rooms are the regions that were not split.</summary>
    public class Region
    {
        public readonly int Index;
        public readonly int X;
        public readonly int Y;
        public readonly int Width;
        public readonly int Height;
        // 0 for the whole map, one more for each split above it.
        public readonly int Level;
        // Index of the region it was split from, or -1 for the whole map.
        public readonly int Parent;

        public Region(int index, int x, int y, int width, int height, int level, int parent)
        {
            Index = index;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Level = level;
            Parent = parent;
        }

        /// <summary>True when the region was not split further.</summary>
        public bool IsRoom { get; internal set; }

        /// <summary>Open edges from this room to other rooms. Zero for regions that were split.</summary>
        public int Entrances { get; internal set; }
    }

    /// <summary>
    /// One wall made by one split, along a grid line. A horizontal run lies between rows
    /// Line - 1 and Line and covers columns Start to Start + Length - 1. A vertical run lies
    /// between columns Line - 1 and Line and covers rows Start to Start + Length - 1. Open marks
    /// the edges along it that can be walked through.
    /// </summary>
    public class WallRun
    {
        public readonly bool Horizontal;
        public readonly int Line;
        public readonly int Start;
        public readonly int Length;
        // The split level of the region it divided plus one, so the first split is level 1.
        public readonly int Level;
        public readonly bool[] Open;

        public WallRun(bool horizontal, int line, int start, int length, int level)
        {
            Horizontal = horizontal;
            Line = line;
            Start = start;
            Length = length;
            Level = level;
            Open = new bool[length];
        }

        /// <summary>Number of open edges along the run.</summary>
        public int OpeningCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Open.Length; i++)
                {
                    if (Open[i])
                    {
                        count++;
                    }
                }

                return count;
            }
        }
    }

    // Steps for the four directions: east, north, west, south.
    private static readonly int[] StepX = { 1, 0, -1, 0 };
    private static readonly int[] StepY = { 0, 1, 0, -1 };

    private readonly int minRoomSize;
    private readonly int maxRoomSize;
    private readonly float stopChance;
    private readonly int cellsPerOpening;
    private readonly Random rng;

    // Walls on the edge east of a cell (toward x + 1) and north of a cell (toward y + 1).
    private readonly bool[] blockedEast;
    private readonly bool[] blockedNorth;
    // The room (a region index) each cell belongs to.
    private readonly int[] cellRoom;

    private readonly List<Region> regions = new List<Region>();
    private readonly List<WallRun> runs = new List<WallRun>();
    private readonly List<int> rooms = new List<int>();

    /// <summary>
    /// Builds the plan. Sizes are in cells. minRoomSize is the narrowest a room may be,
    /// regions wider or longer than maxRoomSize are always split, and smaller ones stop with
    /// stopChance. Each wall gets one opening per cellsPerOpening cells, at least one, and
    /// afterwards every closed wall edge opens with extraOpeningChance.
    /// </summary>
    public MapPlan(int width, int height, int minRoomSize, int maxRoomSize, float stopChance,
                   int cellsPerOpening, float extraOpeningChance, Random rng)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        this.minRoomSize = Math.Max(1, minRoomSize);
        this.maxRoomSize = Math.Max(this.minRoomSize, maxRoomSize);
        this.stopChance = stopChance;
        this.cellsPerOpening = Math.Max(1, cellsPerOpening);
        this.rng = rng;

        blockedEast = new bool[CellCount];
        blockedNorth = new bool[CellCount];
        cellRoom = new int[CellCount];

        Divide(0, 0, Width, Height, 0, -1);
        AddExtraOpenings(extraOpeningChance);
        CountEntrances();
    }

    public int Width { get; }
    public int Height { get; }
    public int CellCount => Width * Height;
    public IReadOnlyList<Region> Regions => regions;
    public IReadOnlyList<WallRun> Runs => runs;
    /// <summary>Region indices of the rooms.</summary>
    public IReadOnlyList<int> Rooms => rooms;

    public int Index(int x, int y) => y * Width + x;
    public int CellX(int cell) => cell % Width;
    public int CellY(int cell) => cell / Width;
    public int RoomOf(int cell) => cellRoom[cell];

    /// <summary>
    /// The neighbouring cell in direction 0 east, 1 north, 2 west or 3 south, or -1 when the
    /// map edge or a wall is in the way.
    /// </summary>
    public int Neighbor(int cell, int direction)
    {
        int x = CellX(cell) + StepX[direction];
        int y = CellY(cell) + StepY[direction];
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            return -1;
        }

        int next = Index(x, y);
        bool blocked = direction switch
        {
            0 => blockedEast[cell],
            1 => blockedNorth[cell],
            2 => blockedEast[next],
            _ => blockedNorth[next]
        };
        return blocked ? -1 : next;
    }

    /// <summary>Number of cells that can be walked to from this cell in one step.</summary>
    public int Degree(int cell)
    {
        int count = 0;
        for (int direction = 0; direction < 4; direction++)
        {
            if (Neighbor(cell, direction) >= 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Walking distance in cell steps from start to every cell, -1 where unreachable.</summary>
    public int[] Distances(int start)
    {
        int[] distance = new int[CellCount];
        for (int i = 0; i < distance.Length; i++)
        {
            distance[i] = -1;
        }

        int[] queue = new int[CellCount];
        int head = 0;
        int tail = 0;
        distance[start] = 0;
        queue[tail++] = start;

        while (head < tail)
        {
            int cell = queue[head++];
            for (int direction = 0; direction < 4; direction++)
            {
                int next = Neighbor(cell, direction);
                if (next < 0 || distance[next] >= 0)
                {
                    continue;
                }

                distance[next] = distance[cell] + 1;
                queue[tail++] = next;
            }
        }

        return distance;
    }

    /// <summary>A one-line summary: size, rooms, walls, dead ends, diameter and reachability.</summary>
    public string Describe()
    {
        int[] fromFirst = Distances(0);
        int reached = 0;
        int farCell = 0;
        for (int i = 0; i < fromFirst.Length; i++)
        {
            if (fromFirst[i] >= 0)
            {
                reached++;
            }

            if (fromFirst[i] > fromFirst[farCell])
            {
                farCell = i;
            }
        }

        // The farthest cell from any cell is one end of a longest shortest path.
        int[] fromFar = Distances(farCell);
        int diameter = 0;
        int deadEndCells = 0;
        for (int i = 0; i < fromFar.Length; i++)
        {
            diameter = Math.Max(diameter, fromFar[i]);
            if (Degree(i) == 1)
            {
                deadEndCells++;
            }
        }

        int deadEndRooms = 0;
        for (int i = 0; i < rooms.Count; i++)
        {
            if (regions[rooms[i]].Entrances == 1)
            {
                deadEndRooms++;
            }
        }

        int maxLevel = 0;
        for (int i = 0; i < runs.Count; i++)
        {
            maxLevel = Math.Max(maxLevel, runs[i].Level);
        }

        return $"{Width} x {Height} cells, {rooms.Count} rooms, {runs.Count} walls up to level {maxLevel}, " +
               $"{deadEndRooms} dead-end rooms, {deadEndCells} dead-end cells, diameter {diameter} steps, " +
               $"{reached} of {CellCount} cells reachable";
    }

    // Splits the region with one wall and divides both halves, or keeps it as a room.
    private void Divide(int x, int y, int width, int height, int level, int parent)
    {
        int index = regions.Count;
        Region region = new Region(index, x, y, width, height, level, parent);
        regions.Add(region);

        bool canSplitRows = height >= 2 * minRoomSize;
        bool canSplitColumns = width >= 2 * minRoomSize;
        if (!ShouldSplit(width, height, canSplitRows, canSplitColumns))
        {
            MakeRoom(region);
            return;
        }

        // A horizontal wall splits the rows. The longer side is cut, a square picks at random.
        bool horizontal = height > width || (height == width && rng.Next(2) == 0);
        if (horizontal && !canSplitRows)
        {
            horizontal = false;
        }
        else if (!horizontal && !canSplitColumns)
        {
            horizontal = true;
        }

        if (horizontal)
        {
            int cut = y + rng.Next(minRoomSize, height - minRoomSize + 1);
            AddRun(true, cut, x, width, level + 1);
            Divide(x, y, width, cut - y, level + 1, index);
            Divide(x, cut, width, y + height - cut, level + 1, index);
        }
        else
        {
            int cut = x + rng.Next(minRoomSize, width - minRoomSize + 1);
            AddRun(false, cut, y, height, level + 1);
            Divide(x, y, cut - x, height, level + 1, index);
            Divide(cut, y, x + width - cut, height, level + 1, index);
        }
    }

    // A region splits when it can and is larger than maxRoomSize, otherwise it stops by chance.
    private bool ShouldSplit(int width, int height, bool canSplitRows, bool canSplitColumns)
    {
        if (!canSplitRows && !canSplitColumns)
        {
            return false;
        }

        if (width > maxRoomSize || height > maxRoomSize)
        {
            return true;
        }

        return rng.NextDouble() >= stopChance;
    }

    private void MakeRoom(Region region)
    {
        region.IsRoom = true;
        rooms.Add(region.Index);

        for (int y = region.Y; y < region.Y + region.Height; y++)
        {
            for (int x = region.X; x < region.X + region.Width; x++)
            {
                cellRoom[Index(x, y)] = region.Index;
            }
        }
    }

    // Records a wall along a grid line, blocks its edges and opens one edge per cellsPerOpening
    // cells, at least one, at distinct random places.
    private void AddRun(bool horizontal, int line, int start, int length, int level)
    {
        WallRun run = new WallRun(horizontal, line, start, length, level);
        runs.Add(run);

        for (int i = 0; i < length; i++)
        {
            if (horizontal)
            {
                blockedNorth[Index(start + i, line - 1)] = true;
            }
            else
            {
                blockedEast[Index(line - 1, start + i)] = true;
            }
        }

        int openings = Math.Min(length, Math.Max(1, length / cellsPerOpening));
        int opened = 0;
        while (opened < openings)
        {
            int offset = rng.Next(length);
            if (run.Open[offset])
            {
                continue;
            }

            OpenEdge(run, offset);
            opened++;
        }
    }

    private void OpenEdge(WallRun run, int offset)
    {
        run.Open[offset] = true;
        if (run.Horizontal)
        {
            blockedNorth[Index(run.Start + offset, run.Line - 1)] = false;
        }
        else
        {
            blockedEast[Index(run.Line - 1, run.Start + offset)] = false;
        }
    }

    // Opens closed wall edges at random, which adds loops and shortcuts. Edges are visited in
    // a fixed order, so the seed still decides the result.
    private void AddExtraOpenings(float chance)
    {
        if (chance <= 0f)
        {
            return;
        }

        for (int r = 0; r < runs.Count; r++)
        {
            WallRun run = runs[r];
            for (int i = 0; i < run.Length; i++)
            {
                if (!run.Open[i] && rng.NextDouble() < chance)
                {
                    OpenEdge(run, i);
                }
            }
        }
    }

    // Counts, for every room, the open edges that lead into another room.
    private void CountEntrances()
    {
        for (int cell = 0; cell < CellCount; cell++)
        {
            // East and north only, so each edge is counted once.
            for (int direction = 0; direction < 2; direction++)
            {
                int next = Neighbor(cell, direction);
                if (next < 0 || cellRoom[next] == cellRoom[cell])
                {
                    continue;
                }

                regions[cellRoom[cell]].Entrances++;
                regions[cellRoom[next]].Entrances++;
            }
        }
    }
}