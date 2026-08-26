using UnityEngine;
using UnityEngine.Tilemaps;
using Unity.Netcode;
using System.Collections.Generic;

public class Map : NetworkBehaviour
{
    [Header("Tilemap")]
    public Tilemap tileMap;
    public TileBase[] tiles;

    [Header("Map Settings")]
    [SerializeField] private int mapSizeX = 80;
    [SerializeField] private int mapSizeY = 20;

    [Header("Noise Settings")]
    [SerializeField] private float perlinScale = 5f;

    [Header("Bridge Settings")]
    [SerializeField] private int maxBridgeWidth = 5;

    private float[,] mapPerlinNoiseValue;

    // 0 = mapa jeszcze nie została wygenerowana
    public NetworkVariable<int> MapSeed = new NetworkVariable<int>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    // Zapobiega generowaniu dwa razy tego samego seeda
    private int lastGeneratedSeed = -1;

    private void Start()
    {
        Debug.Log(
        $"MAP START | " +
        $"Object={gameObject.name} | " +
        $"IsSpawned={IsSpawned} | " +
        $"NetworkManager={(NetworkManager.Singleton != null)}"
    );
    }
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        Debug.Log(
            $"Map OnNetworkSpawn | Server: {IsServer} | Host: {IsHost} | Client: {IsClient}"
        );

        // Nasłuchuj zmian seeda
        MapSeed.OnValueChanged += OnSeedChanged;

        // TYLKO HOST / SERVER LOSUJE SEED
        if (IsServer)
        {
            int newSeed = Random.Range(1, 1000000);

            Debug.Log("HOST wygenerował seed mapy: " + newSeed);

            MapSeed.Value = newSeed;
        }

        // Klient dołączający później może już mieć
        // zsynchronizowaną wartość NetworkVariable.
        TryGenerateMap(MapSeed.Value);
    }


    private void OnSeedChanged(int oldSeed, int newSeed)
    {
        Debug.Log(
            $"Seed zmieniony: {oldSeed} -> {newSeed}"
        );

        TryGenerateMap(newSeed);
    }


    private void TryGenerateMap(int seed)
    {
        // 0 oznacza, że host jeszcze nie ustawił seeda
        if (seed == 0)
            return;

        // Nie generuj dwa razy tego samego
        if (lastGeneratedSeed == seed)
            return;

        lastGeneratedSeed = seed;

        Debug.Log(
            $"Generuję mapę z seedem: {seed} | " +
            $"IsHost: {IsHost}"
        );

        GenerateMap(
            mapSizeX,
            mapSizeY,
            seed
        );
    }


    private void GenerateMap(
        int width,
        int height,
        int seed
    )
    {
        mapPerlinNoiseValue =
            new float[width, height];

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                float xCoord =
                    ((float)x / 100f) * perlinScale + seed;

                float yCoord =
                    ((float)y / 100f) * perlinScale + seed;

                mapPerlinNoiseValue[x, y] =
                    Mathf.PerlinNoise(
                        xCoord,
                        yCoord
                    );
            }
        }

        BuildMap(width, height);
    }


    private void BuildMap(
        int width,
        int height
    )
    {
        if (tileMap == null)
        {
            Debug.LogError(
                "TileMap nie jest ustawiony!"
            );

            return;
        }

        if (tiles == null || tiles.Length < 4)
        {
            Debug.LogError(
                "Musisz ustawić minimum 4 tile!"
            );

            return;
        }

        tileMap.ClearAllTiles();

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                TileBase selectedTile =
                    GetTileByNoise(
                        mapPerlinNoiseValue[x, y]
                    );

                tileMap.SetTile(
                    new Vector3Int(x, y, 0),
                    selectedTile
                );
            }
        }

        GenerateBridges(width, height);

        Debug.Log(
            $"Mapa wygenerowana. Seed: {MapSeed.Value}"
        );
    }


    private void GenerateBridges(
        int width,
        int height
    )
    {
        bool[,] visited = new bool[width, height];

        for (int startX = 0; startX < width; startX++)
        {
            for (int startY = 0; startY < height; startY++)
            {
                if (visited[startX, startY])
                    continue;

                if (!IsWater(startX, startY))
                    continue;

                Queue<Vector2Int> queue = new Queue<Vector2Int>();
                List<Vector2Int> region = new List<Vector2Int>();

                queue.Enqueue(new Vector2Int(startX, startY));
                visited[startX, startY] = true;

                bool touchesTop = false;
                bool touchesBottom = false;
                int minX = startX;
                int maxX = startX;

                while (queue.Count > 0)
                {
                    Vector2Int cell = queue.Dequeue();
                    region.Add(cell);

                    minX = Mathf.Min(minX, cell.x);
                    maxX = Mathf.Max(maxX, cell.x);

                    if (cell.y == 0)
                        touchesBottom = true;

                    if (cell.y == height - 1)
                        touchesTop = true;

                    TryVisitWater(cell.x + 1, cell.y, width, height, visited, queue);
                    TryVisitWater(cell.x - 1, cell.y, width, height, visited, queue);
                    TryVisitWater(cell.x, cell.y + 1, width, height, visited, queue);
                    TryVisitWater(cell.x, cell.y - 1, width, height, visited, queue);
                }

                int riverWidth = maxX - minX + 1;

                if (!touchesTop || !touchesBottom)
                    continue;

                if (riverWidth > maxBridgeWidth)
                    continue;

                CreateBridge(region, minX, maxX, height);
            }
        }
    }


    private void CreateBridge(
        List<Vector2Int> region,
        int minX,
        int maxX,
        int height
    )
    {
        int[] rowWaterCount = new int[height];

        for (int i = 0; i < region.Count; i++)
        {
            rowWaterCount[region[i].y]++;
        }

        int bridgeY = height / 2;
        int bestScore = -1;

        for (int y = 0; y < height; y++)
        {
            if (rowWaterCount[y] <= 0)
                continue;

            if (rowWaterCount[y] > bestScore)
            {
                bestScore = rowWaterCount[y];
                bridgeY = y;
            }
        }

        int fromX = Mathf.Max(0, minX - 1);
        int toX = Mathf.Min(mapSizeX - 1, maxX + 1);

        for (int x = fromX; x <= toX; x++)
        {
            tileMap.SetTile(
                new Vector3Int(x, bridgeY, 0),
                tiles[3]
            );
        }

        Debug.Log(
            $"Wygenerowano most na y={bridgeY} od x={fromX} do x={toX}"
        );
    }


    private void TryVisitWater(
        int x,
        int y,
        int width,
        int height,
        bool[,] visited,
        Queue<Vector2Int> queue
    )
    {
        if (x < 0 || x >= width || y < 0 || y >= height)
            return;

        if (visited[x, y])
            return;

        if (!IsWater(x, y))
            return;

        visited[x, y] = true;
        queue.Enqueue(new Vector2Int(x, y));
    }


    private bool IsWater(int x, int y)
    {
        return mapPerlinNoiseValue[x, y] < 0.3f;
    }


    private TileBase GetTileByNoise(float noise)
    {
        if (noise < 0.3f)
            return tiles[1]; // Water

        if (noise < 0.45f)
            return tiles[2]; // Sand

        if (noise < 0.7f)
            return tiles[0]; // Grass

        return tiles[3]; // Wood / Mountain
    }


    public override void OnNetworkDespawn()
    {
        MapSeed.OnValueChanged -= OnSeedChanged;

        base.OnNetworkDespawn();
    }
}
