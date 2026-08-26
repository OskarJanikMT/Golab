using System;
using System.Collections.Generic;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

public class UnitPlacementManager : NetworkBehaviour
{
    private const int StartingMoney = 1000;
    private const float PlacementDurationSeconds = 120f;

    private static readonly UnitDefinition[] UnitDefinitions =
    {
        new UnitDefinition(8, 6, 2, 1, 17),
        new UnitDefinition(10, 5, 3, 1, 19),
        new UnitDefinition(10, 6, 3, 1, 20),
        new UnitDefinition(10, 8, 3, 1, 21),
        new UnitDefinition(10, 4, 3, 1, 18),
        new UnitDefinition(10, 3, 3, 1, 17),
        new UnitDefinition(10, 5, 2, 1, 18),
        new UnitDefinition(12, 5, 3, 1, 21),
        new UnitDefinition(14, 8, 3, 1, 26),
        new UnitDefinition(20, 5, 3, 1, 29),
        new UnitDefinition(20, 10, 3, 1, 34),
        new UnitDefinition(15, 10, 2, 2, 29),
        new UnitDefinition(16, 6, 3, 2, 27),
        new UnitDefinition(20, 8, 2, 2, 32),
        new UnitDefinition(20, 6, 2, 2, 30),
        new UnitDefinition(20, 9, 3, 2, 34),
        new UnitDefinition(25, 15, 2, 2, 44),
        new UnitDefinition(25, 4, 3, 2, 34),
        new UnitDefinition(25, 6, 3, 2, 36),
        new UnitDefinition(30, 3, 4, 2, 39),
        new UnitDefinition(30, 5, 3, 2, 40)
    };

    private readonly Dictionary<int, GameObject> spawnedUnits =
        new Dictionary<int, GameObject>();

    private readonly List<Button> unitButtons =
        new List<Button>();

    private readonly List<Image> unitButtonBackgrounds =
        new List<Image>();

    private readonly List<TMP_Text> unitButtonLabels =
        new List<TMP_Text>();

    private NetworkList<PlacedUnitState> placedUnits;
    private readonly NetworkVariable<double> placementEndTime =
        new NetworkVariable<double>(
            0d,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    private Tilemap tilemap;
    private Grid grid;
    private Camera mainCamera;
    private Transform unitsRoot;

    private Canvas gameplayCanvas;
    private TMP_Text budgetLabel;
    private TMP_Text timerLabel;
    private TMP_Text infoLabel;
    private TMP_Text detailLabel;
    private TMP_Text detailTitle;
    private Image detailIcon;
    private Button sellButton;
    private GameObject detailPanel;

    private Sprite squareSprite;
    private int selectedUnitType = -1;
    private int selectedPlacedUnitId = -1;

    private void Awake()
    {
        placedUnits = new NetworkList<PlacedUnitState>();
    }

    private void Start()
    {
        tilemap = FindAnyObjectByType<Tilemap>();
        grid = FindAnyObjectByType<Grid>();

        if (grid == null && tilemap != null)
        {
            grid = tilemap.layoutGrid;
        }

        mainCamera = Camera.main;

        EnsureUnitsRoot();
        EnsureRuntimeUi();
        RefreshUi();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        placedUnits.OnListChanged += OnPlacedUnitsChanged;
        placementEndTime.OnValueChanged += OnPlacementEndTimeChanged;

        if (IsServer && placementEndTime.Value <= 0d)
        {
            placementEndTime.Value =
                NetworkManager.ServerTime.Time + PlacementDurationSeconds;
        }

        for (int i = 0; i < placedUnits.Count; i++)
        {
            CreateOrUpdateUnitVisual(placedUnits[i]);
        }

        RefreshUi();
    }

    private void Update()
    {
        if (!IsClient || !IsSpawned)
            return;

        if (mainCamera == null)
            mainCamera = Camera.main;

        RefreshTimerOnly();

        if (Mouse.current == null)
            return;

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            HandleUnitSelectionClick();
        }

        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            HandlePlacementClick();
        }
    }

    public override void OnNetworkDespawn()
    {
        placedUnits.OnListChanged -= OnPlacedUnitsChanged;
        placementEndTime.OnValueChanged -= OnPlacementEndTimeChanged;
        base.OnNetworkDespawn();
    }

    public override void OnDestroy()
    {
        if (placedUnits != null)
        {
            placedUnits.Dispose();
        }

        base.OnDestroy();
    }

    private void HandlePlacementClick()
    {
        if (!IsPlacementPhaseActive())
            return;

        if (selectedUnitType < 0)
            return;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        if (grid == null)
            return;

        int remainingMoney = GetRemainingMoney(NetworkManager.Singleton.LocalClientId);
        UnitDefinition definition = UnitDefinitions[selectedUnitType];

        if (definition.Cost > remainingMoney)
        {
            infoLabel.text = "Za malo monet na te jednostke.";
            return;
        }

        Vector3Int cellPosition = GetMouseCellPosition();
        TryPlaceUnitServerRpc(cellPosition.x, cellPosition.y, selectedUnitType);
    }

    private void HandleUnitSelectionClick()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        Vector3Int cellPosition = GetMouseCellPosition();
        int unitIndex = FindUnitIndexAt(cellPosition.x, cellPosition.y);

        if (unitIndex < 0)
        {
            selectedPlacedUnitId = -1;
            UpdateDetailPanel(null);
            return;
        }

        PlacedUnitState unit = placedUnits[unitIndex];
        selectedPlacedUnitId = unit.UnitId;
        UpdateDetailPanel(unit);
    }

    private Vector3Int GetMouseCellPosition()
    {
        Vector3 worldPoint =
            mainCamera.ScreenToWorldPoint(Mouse.current.position.ReadValue());

        return grid.WorldToCell(worldPoint);
    }

    private void OnPlacedUnitsChanged(NetworkListEvent<PlacedUnitState> changeEvent)
    {
        switch (changeEvent.Type)
        {
            case NetworkListEvent<PlacedUnitState>.EventType.Add:
            case NetworkListEvent<PlacedUnitState>.EventType.Value:
                CreateOrUpdateUnitVisual(changeEvent.Value);
                break;

            case NetworkListEvent<PlacedUnitState>.EventType.Remove:
                RemoveUnitVisual(changeEvent.Value);
                break;

            case NetworkListEvent<PlacedUnitState>.EventType.Clear:
                ClearUnitVisuals();
                break;
        }

        if (selectedPlacedUnitId >= 0)
        {
            int selectedIndex = FindUnitIndexById(selectedPlacedUnitId);
            UpdateDetailPanel(
                selectedIndex >= 0
                    ? placedUnits[selectedIndex]
                    : (PlacedUnitState?)null
            );
        }

        RefreshUi();
    }

    private void OnPlacementEndTimeChanged(double oldValue, double newValue)
    {
        RefreshUi();
    }

    [Rpc(SendTo.Server)]
    private void TryPlaceUnitServerRpc(
        int cellX,
        int cellY,
        int unitType,
        RpcParams rpcParams = default
    )
    {
        if (tilemap == null)
            tilemap = FindAnyObjectByType<Tilemap>();

        if (grid == null)
            grid = FindAnyObjectByType<Grid>();

        if (grid == null && tilemap != null)
            grid = tilemap.layoutGrid;

        if (tilemap == null || grid == null)
            return;

        if (!IsPlacementPhaseActiveServer())
            return;

        if (unitType < 0 || unitType >= UnitDefinitions.Length)
            return;

        Vector3Int cell = new Vector3Int(cellX, cellY, 0);

        if (!tilemap.HasTile(cell))
            return;

        if (HasUnitAt(cellX, cellY))
            return;

        ulong senderClientId = rpcParams.Receive.SenderClientId;
        UnitDefinition definition = UnitDefinitions[unitType];

        if (GetRemainingMoney(senderClientId) < definition.Cost)
            return;

        placedUnits.Add(
            new PlacedUnitState
            {
                UnitId = GetNextUnitId(),
                OwnerClientId = senderClientId,
                CellX = cellX,
                CellY = cellY,
                UnitType = unitType
            }
        );
    }

    [Rpc(SendTo.Server)]
    private void SellUnitServerRpc(
        int unitId,
        RpcParams rpcParams = default
    )
    {
        if (!IsPlacementPhaseActiveServer())
            return;

        ulong senderClientId = rpcParams.Receive.SenderClientId;

        for (int i = 0; i < placedUnits.Count; i++)
        {
            if (
                placedUnits[i].UnitId == unitId &&
                placedUnits[i].OwnerClientId == senderClientId
            )
            {
                placedUnits.RemoveAt(i);
                return;
            }
        }
    }

    private bool HasUnitAt(int x, int y)
    {
        return FindUnitIndexAt(x, y) >= 0;
    }

    private int FindUnitIndexAt(int x, int y)
    {
        for (int i = 0; i < placedUnits.Count; i++)
        {
            if (placedUnits[i].CellX == x && placedUnits[i].CellY == y)
                return i;
        }

        return -1;
    }

    private int FindUnitIndexById(int unitId)
    {
        for (int i = 0; i < placedUnits.Count; i++)
        {
            if (placedUnits[i].UnitId == unitId)
                return i;
        }

        return -1;
    }

    private int GetNextUnitId()
    {
        int maxId = 0;

        for (int i = 0; i < placedUnits.Count; i++)
        {
            maxId = Mathf.Max(maxId, placedUnits[i].UnitId);
        }

        return maxId + 1;
    }

    private int GetRemainingMoney(ulong clientId)
    {
        int spent = 0;

        for (int i = 0; i < placedUnits.Count; i++)
        {
            PlacedUnitState unit = placedUnits[i];

            if (unit.OwnerClientId == clientId)
            {
                spent += UnitDefinitions[unit.UnitType].Cost;
            }
        }

        return StartingMoney - spent;
    }

    private bool IsPlacementPhaseActive()
    {
        if (!IsSpawned)
            return false;

        return GetPlacementTimeRemaining() > 0d;
    }

    private bool IsPlacementPhaseActiveServer()
    {
        return placementEndTime.Value > NetworkManager.ServerTime.Time;
    }

    private double GetPlacementTimeRemaining()
    {
        if (!IsSpawned || placementEndTime.Value <= 0d)
            return PlacementDurationSeconds;

        return Math.Max(0d, placementEndTime.Value - NetworkManager.ServerTime.Time);
    }

    private void CreateOrUpdateUnitVisual(PlacedUnitState unit)
    {
        EnsureUnitsRoot();

        int key = unit.UnitId;

        if (spawnedUnits.TryGetValue(key, out GameObject existingUnit))
        {
            UpdateVisual(existingUnit, unit);
            return;
        }

        GameObject visual = new GameObject(
            $"Unit_{unit.UnitId}"
        );

        visual.transform.SetParent(unitsRoot, false);

        SpriteRenderer renderer = visual.AddComponent<SpriteRenderer>();
        renderer.sprite = GetSquareSprite();
        renderer.sortingOrder = 20;

        GameObject labelObject = new GameObject(
            "Label",
            typeof(TextMesh)
        );
        labelObject.transform.SetParent(visual.transform, false);

        TextMesh label = labelObject.GetComponent<TextMesh>();
        label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center;
        label.characterSize = 0.14f;
        label.fontSize = 42;
        label.color = Color.black;

        UpdateVisual(visual, unit);

        spawnedUnits[key] = visual;
    }

    private void UpdateVisual(GameObject visual, PlacedUnitState unit)
    {
        if (grid == null)
            grid = FindAnyObjectByType<Grid>();

        if (grid == null && tilemap != null)
            grid = tilemap.layoutGrid;

        UnitDefinition definition = UnitDefinitions[unit.UnitType];
        SpriteRenderer renderer = visual.GetComponent<SpriteRenderer>();

        if (renderer != null)
        {
            renderer.color = definition.IconColor;
        }

        Vector3 cellCenter =
            grid != null
                ? grid.GetCellCenterWorld(
                    new Vector3Int(unit.CellX, unit.CellY, 0)
                )
                : new Vector3(unit.CellX + 0.5f, unit.CellY + 0.5f, 0f);

        visual.transform.position = new Vector3(
            cellCenter.x,
            cellCenter.y,
            0f
        );
        visual.transform.localScale = new Vector3(0.82f, 0.82f, 1f);

        TextMesh label = visual.GetComponentInChildren<TextMesh>();

        if (label != null)
        {
            label.text = definition.ShortName;
            label.transform.localPosition = new Vector3(0f, 0f, -0.1f);
        }
    }

    private void RemoveUnitVisual(PlacedUnitState unit)
    {
        if (!spawnedUnits.TryGetValue(unit.UnitId, out GameObject visual))
            return;

        spawnedUnits.Remove(unit.UnitId);
        Destroy(visual);
    }

    private void ClearUnitVisuals()
    {
        foreach (GameObject unit in spawnedUnits.Values)
        {
            if (unit != null)
            {
                Destroy(unit);
            }
        }

        spawnedUnits.Clear();
    }

    private void EnsureUnitsRoot()
    {
        if (unitsRoot != null)
            return;

        GameObject existingRoot = GameObject.Find("UnitsRoot");

        if (existingRoot != null)
        {
            unitsRoot = existingRoot.transform;
            return;
        }

        GameObject root = new GameObject("UnitsRoot");
        unitsRoot = root.transform;
    }

    private void EnsureRuntimeUi()
    {
        if (gameplayCanvas != null)
            return;

        EnsureEventSystem();

        squareSprite = GetSquareSprite();

        GameObject canvasObject = new GameObject(
            "GameplayCanvas",
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster)
        );

        gameplayCanvas = canvasObject.GetComponent<Canvas>();
        gameplayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        gameplayCanvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        CreateTopBar(canvasObject.transform);
        CreateBottomUnitScroll(canvasObject.transform);
        CreateDetailPanel(canvasObject.transform);
    }

    private void CreateTopBar(Transform parent)
    {
        GameObject topBar = new GameObject("TopBar", typeof(Image));
        topBar.transform.SetParent(parent, false);

        Image image = topBar.GetComponent<Image>();
        image.sprite = squareSprite;
        image.type = Image.Type.Sliced;
        image.color = new Color(0.07f, 0.09f, 0.13f, 0.9f);

        RectTransform rect = topBar.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -18f);
        rect.sizeDelta = new Vector2(720f, 96f);

        budgetLabel = CreateText(
            "BudgetLabel",
            topBar.transform,
            TextAlignmentOptions.Left,
            34
        );
        RectTransform budgetRect = budgetLabel.rectTransform;
        budgetRect.anchorMin = new Vector2(0f, 0f);
        budgetRect.anchorMax = new Vector2(0.5f, 1f);
        budgetRect.offsetMin = new Vector2(24f, 10f);
        budgetRect.offsetMax = new Vector2(-12f, -10f);

        timerLabel = CreateText(
            "TimerLabel",
            topBar.transform,
            TextAlignmentOptions.Right,
            34
        );
        RectTransform timerRect = timerLabel.rectTransform;
        timerRect.anchorMin = new Vector2(0.5f, 0f);
        timerRect.anchorMax = new Vector2(1f, 1f);
        timerRect.offsetMin = new Vector2(12f, 10f);
        timerRect.offsetMax = new Vector2(-24f, -10f);
    }

    private void CreateBottomUnitScroll(Transform parent)
    {
        GameObject panel = new GameObject("UnitBarPanel", typeof(Image));
        panel.transform.SetParent(parent, false);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.sprite = squareSprite;
        panelImage.type = Image.Type.Sliced;
        panelImage.color = new Color(0.08f, 0.1f, 0.14f, 0.9f);

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0f);
        panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 24f);
        panelRect.sizeDelta = new Vector2(1680f, 150f);

        GameObject viewport = new GameObject(
            "Viewport",
            typeof(Image),
            typeof(RectMask2D)
        );
        viewport.transform.SetParent(panel.transform, false);

        Image viewportImage = viewport.GetComponent<Image>();
        viewportImage.sprite = squareSprite;
        viewportImage.type = Image.Type.Sliced;
        viewportImage.color = new Color(1f, 1f, 1f, 0.04f);

        RectTransform viewportRect = viewport.GetComponent<RectTransform>();
        viewportRect.anchorMin = new Vector2(0f, 0f);
        viewportRect.anchorMax = new Vector2(1f, 1f);
        viewportRect.offsetMin = new Vector2(16f, 16f);
        viewportRect.offsetMax = new Vector2(-16f, -16f);

        GameObject scrollView = new GameObject(
            "UnitScrollView",
            typeof(ScrollRect)
        );
        scrollView.transform.SetParent(panel.transform, false);

        RectTransform scrollRectTransform = scrollView.GetComponent<RectTransform>();
        scrollRectTransform.anchorMin = new Vector2(0f, 0f);
        scrollRectTransform.anchorMax = new Vector2(1f, 1f);
        scrollRectTransform.offsetMin = new Vector2(16f, 16f);
        scrollRectTransform.offsetMax = new Vector2(-16f, -16f);

        GameObject content = new GameObject(
            "Content",
            typeof(RectTransform),
            typeof(HorizontalLayoutGroup),
            typeof(ContentSizeFitter)
        );
        content.transform.SetParent(viewport.transform, false);

        RectTransform contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 0f);
        contentRect.anchorMax = new Vector2(0f, 1f);
        contentRect.pivot = new Vector2(0f, 0.5f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 118f);

        HorizontalLayoutGroup layout = content.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 14f;
        layout.padding = new RectOffset(6, 6, 0, 0);
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = false;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        ScrollRect scrollRect = scrollView.GetComponent<ScrollRect>();
        scrollRect.horizontal = true;
        scrollRect.vertical = false;
        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;
        scrollRect.scrollSensitivity = 40f;
        scrollRect.inertia = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        for (int i = 0; i < UnitDefinitions.Length; i++)
        {
            CreateUnitButton(content.transform, i);
        }

        infoLabel = CreateText(
            "InfoLabel",
            panel.transform,
            TextAlignmentOptions.Center,
            22
        );

        RectTransform infoRect = infoLabel.rectTransform;
        infoRect.anchorMin = new Vector2(0.5f, 1f);
        infoRect.anchorMax = new Vector2(0.5f, 1f);
        infoRect.pivot = new Vector2(0.5f, 0f);
        infoRect.anchoredPosition = new Vector2(0f, 12f);
        infoRect.sizeDelta = new Vector2(900f, 30f);
    }

    private void CreateUnitButton(Transform parent, int unitType)
    {
        GameObject buttonObject = new GameObject(
            $"UnitButton_{unitType}",
            typeof(Image),
            typeof(Button),
            typeof(LayoutElement)
        );
        buttonObject.transform.SetParent(parent, false);

        LayoutElement element = buttonObject.GetComponent<LayoutElement>();
        element.preferredWidth = 250f;
        element.preferredHeight = 118f;
        element.minWidth = 250f;
        element.minHeight = 118f;
        element.flexibleWidth = 0f;
        element.flexibleHeight = 0f;

        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.sizeDelta = new Vector2(250f, 118f);

        Image background = buttonObject.GetComponent<Image>();
        background.sprite = squareSprite;
        background.type = Image.Type.Sliced;
        background.color = new Color(0.78f, 0.82f, 0.88f, 0.98f);

        Button button = buttonObject.GetComponent<Button>();
        int capturedType = unitType;
        button.onClick.AddListener(() => SelectUnitType(capturedType));

        GameObject iconBackgroundObject = new GameObject("IconBackground", typeof(Image));
        iconBackgroundObject.transform.SetParent(buttonObject.transform, false);

        Image iconBackground = iconBackgroundObject.GetComponent<Image>();
        iconBackground.sprite = squareSprite;
        iconBackground.type = Image.Type.Sliced;
        iconBackground.color = Color.white;

        RectTransform iconBackgroundRect = iconBackgroundObject.GetComponent<RectTransform>();
        iconBackgroundRect.anchorMin = new Vector2(0f, 0.5f);
        iconBackgroundRect.anchorMax = new Vector2(0f, 0.5f);
        iconBackgroundRect.pivot = new Vector2(0f, 0.5f);
        iconBackgroundRect.anchoredPosition = new Vector2(14f, 0f);
        iconBackgroundRect.sizeDelta = new Vector2(72f, 72f);

        GameObject iconObject = new GameObject("Icon", typeof(Image));
        iconObject.transform.SetParent(iconBackgroundObject.transform, false);

        Image icon = iconObject.GetComponent<Image>();
        icon.sprite = squareSprite;
        icon.color = Color.white;

        RectTransform iconRect = iconObject.GetComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0.1f, 0.1f);
        iconRect.anchorMax = new Vector2(0.9f, 0.9f);
        iconRect.offsetMin = Vector2.zero;
        iconRect.offsetMax = Vector2.zero;

        TMP_Text iconText = CreateText(
            "IconText",
            iconBackgroundObject.transform,
            TextAlignmentOptions.Center,
            21
        );
        iconText.text = UnitDefinitions[unitType].ShortName;
        iconText.color = Color.black;

        RectTransform iconTextRect = iconText.rectTransform;
        iconTextRect.anchorMin = Vector2.zero;
        iconTextRect.anchorMax = Vector2.one;
        iconTextRect.offsetMin = Vector2.zero;
        iconTextRect.offsetMax = Vector2.zero;

        TMP_Text label = CreateText(
            "StatsLabel",
            buttonObject.transform,
            TextAlignmentOptions.Left,
            13
        );
        label.color = Color.black;
        label.lineSpacing = -18f;
        label.text = UnitDefinitions[unitType].GetStatsText();

        RectTransform labelRect = label.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 0f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.offsetMin = new Vector2(96f, 6f);
        labelRect.offsetMax = new Vector2(-8f, -6f);

        unitButtons.Add(button);
        unitButtonBackgrounds.Add(background);
        unitButtonLabels.Add(label);
    }

    private void CreateDetailPanel(Transform parent)
    {
        detailPanel = new GameObject("UnitDetailPanel", typeof(Image));
        detailPanel.transform.SetParent(parent, false);

        Image panelImage = detailPanel.GetComponent<Image>();
        panelImage.sprite = squareSprite;
        panelImage.type = Image.Type.Sliced;
        panelImage.color = new Color(0.08f, 0.1f, 0.14f, 0.92f);

        RectTransform panelRect = detailPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(1f, 0f);
        panelRect.anchorMax = new Vector2(1f, 0f);
        panelRect.pivot = new Vector2(1f, 0f);
        panelRect.anchoredPosition = new Vector2(-24f, 190f);
        panelRect.sizeDelta = new Vector2(360f, 250f);

        GameObject iconObject = new GameObject("DetailIcon", typeof(Image));
        iconObject.transform.SetParent(detailPanel.transform, false);

        detailIcon = iconObject.GetComponent<Image>();
        detailIcon.sprite = squareSprite;

        RectTransform iconRect = iconObject.GetComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0f, 1f);
        iconRect.anchorMax = new Vector2(0f, 1f);
        iconRect.pivot = new Vector2(0f, 1f);
        iconRect.anchoredPosition = new Vector2(18f, -18f);
        iconRect.sizeDelta = new Vector2(92f, 92f);

        detailTitle = CreateText(
            "DetailTitle",
            detailPanel.transform,
            TextAlignmentOptions.Left,
            26
        );

        RectTransform titleRect = detailTitle.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.anchoredPosition = new Vector2(124f, -16f);
        titleRect.sizeDelta = new Vector2(-136f, 34f);

        detailLabel = CreateText(
            "DetailLabel",
            detailPanel.transform,
            TextAlignmentOptions.Left,
            22
        );

        RectTransform detailRect = detailLabel.rectTransform;
        detailRect.anchorMin = new Vector2(0f, 0f);
        detailRect.anchorMax = new Vector2(1f, 1f);
        detailRect.offsetMin = new Vector2(18f, 58f);
        detailRect.offsetMax = new Vector2(-18f, -78f);

        GameObject sellButtonObject = new GameObject(
            "SellButton",
            typeof(Image),
            typeof(Button)
        );
        sellButtonObject.transform.SetParent(detailPanel.transform, false);

        Image sellImage = sellButtonObject.GetComponent<Image>();
        sellImage.sprite = squareSprite;
        sellImage.type = Image.Type.Sliced;
        sellImage.color = new Color(0.68f, 0.26f, 0.2f, 1f);

        sellButton = sellButtonObject.GetComponent<Button>();
        sellButton.onClick.AddListener(TrySellSelectedUnit);

        RectTransform sellRect = sellButtonObject.GetComponent<RectTransform>();
        sellRect.anchorMin = new Vector2(1f, 0f);
        sellRect.anchorMax = new Vector2(1f, 0f);
        sellRect.pivot = new Vector2(1f, 0f);
        sellRect.anchoredPosition = new Vector2(-18f, 18f);
        sellRect.sizeDelta = new Vector2(136f, 42f);

        TMP_Text sellText = CreateText(
            "SellText",
            sellButtonObject.transform,
            TextAlignmentOptions.Center,
            22
        );
        sellText.text = "Sprzedaj";

        RectTransform sellTextRect = sellText.rectTransform;
        sellTextRect.anchorMin = Vector2.zero;
        sellTextRect.anchorMax = Vector2.one;
        sellTextRect.offsetMin = Vector2.zero;
        sellTextRect.offsetMax = Vector2.zero;

        detailPanel.SetActive(false);
    }

    private TMP_Text CreateText(
        string objectName,
        Transform parent,
        TextAlignmentOptions alignment,
        float fontSize
    )
    {
        GameObject labelObject = new GameObject(
            objectName,
            typeof(TextMeshProUGUI)
        );
        labelObject.transform.SetParent(parent, false);

        TMP_Text text = labelObject.GetComponent<TMP_Text>();
        text.text = string.Empty;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = Color.white;

        return text;
    }

    private void SelectUnitType(int unitType)
    {
        selectedUnitType = unitType;
        RefreshUi();
    }

    private void TrySellSelectedUnit()
    {
        if (selectedPlacedUnitId < 0)
            return;

        if (!IsPlacementPhaseActive())
            return;

        SellUnitServerRpc(selectedPlacedUnitId);
    }

    private void RefreshUi()
    {
        for (int i = 0; i < UnitDefinitions.Length; i++)
        {
            unitButtonLabels[i].text = UnitDefinitions[i].GetStatsText();
        }

        RefreshTimerOnly();

        if (!IsClient || !IsSpawned)
            return;

        ulong localClientId = NetworkManager.Singleton.LocalClientId;
        int remainingMoney = GetRemainingMoney(localClientId);

        budgetLabel.text = $"Monety: {remainingMoney} / {StartingMoney}";

        for (int i = 0; i < UnitDefinitions.Length; i++)
        {
            UnitDefinition definition = UnitDefinitions[i];

            bool affordable = definition.Cost <= remainingMoney;
            bool placementActive = IsPlacementPhaseActive();
            bool selected = i == selectedUnitType;

            unitButtons[i].interactable = placementActive && affordable;
            unitButtonBackgrounds[i].color =
                selected
                    ? new Color(0.96f, 0.8f, 0.26f, 1f)
                    : affordable
                        ? new Color(0.78f, 0.82f, 0.88f, 0.98f)
                        : new Color(0.45f, 0.45f, 0.45f, 0.98f);
        }

        if (!IsPlacementPhaseActive())
        {
            infoLabel.text = "Faza rozstawiania zakonczona.";
        }
        else if (selectedUnitType >= 0)
        {
            infoLabel.text =
                $"Wybrano {UnitDefinitions[selectedUnitType].Name}. PPM stawia jednostke.";
        }
        else
        {
            infoLabel.text =
                "Wybierz jednostke z paska, PPM stawia, LPM wybiera postawiona jednostke.";
        }

        if (selectedPlacedUnitId >= 0)
        {
            int selectedIndex = FindUnitIndexById(selectedPlacedUnitId);
            UpdateDetailPanel(
                selectedIndex >= 0
                    ? placedUnits[selectedIndex]
                    : (PlacedUnitState?)null
            );
        }
    }

    private void RefreshTimerOnly()
    {
        if (timerLabel == null)
            return;

        double secondsLeft = GetPlacementTimeRemaining();
        TimeSpan time = TimeSpan.FromSeconds(secondsLeft);

        timerLabel.text =
            $"Rozstawianie: {time.Minutes:00}:{time.Seconds:00}";
    }

    private void UpdateDetailPanel(PlacedUnitState? unitState)
    {
        if (detailPanel == null)
            return;

        if (!unitState.HasValue)
        {
            detailPanel.SetActive(false);
            return;
        }

        PlacedUnitState unit = unitState.Value;
        UnitDefinition definition = UnitDefinitions[unit.UnitType];

        detailPanel.SetActive(true);
        detailIcon.color = definition.IconColor;
        detailTitle.text = definition.Name;
        detailLabel.text =
            definition.GetStatsText() +
            $"\nPole: {unit.CellX}, {unit.CellY}";

        bool isOwner =
            IsClient &&
            unit.OwnerClientId == NetworkManager.Singleton.LocalClientId;

        sellButton.gameObject.SetActive(
            isOwner && IsPlacementPhaseActive()
        );
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current != null)
            return;

        GameObject eventSystemObject = new GameObject(
            "EventSystem",
            typeof(EventSystem),
            typeof(InputSystemUIInputModule)
        );

        eventSystemObject.GetComponent<EventSystem>().sendNavigationEvents = true;
    }

    private Sprite GetSquareSprite()
    {
        if (squareSprite != null)
            return squareSprite;

        squareSprite = Sprite.Create(
            Texture2D.whiteTexture,
            new Rect(0f, 0f, 1f, 1f),
            new Vector2(0.5f, 0.5f),
            1f
        );

        return squareSprite;
    }

    private readonly struct UnitDefinition
    {
        public readonly int Hp;
        public readonly int Dmg;
        public readonly int Move;
        public readonly int Heal;
        public readonly int Cost;

        public UnitDefinition(
            int hp,
            int dmg,
            int move,
            int heal,
            int cost
        )
        {
            Hp = hp;
            Dmg = dmg;
            Move = move;
            Heal = heal;
            Cost = cost;
        }

        public string Name => $"Jednostka {ShortName}";

        public string ShortName
        {
            get
            {
                int index = Array.IndexOf(UnitDefinitions, this) + 1;
                return $"U{index}";
            }
        }

        public Color IconColor
        {
            get
            {
                int index = Array.IndexOf(UnitDefinitions, this);
                return Color.HSVToRGB((index * 0.073f) % 1f, 0.62f, 0.95f);
            }
        }

        public string GetStatsText()
        {
            return
                $"HP: {Hp}\n" +
                $"DMG: {Dmg}\n" +
                $"MOVE: {Move}\n" +
                $"HEAL: +{Heal}\n" +
                $"COST: {Cost}";
        }
    }

    public struct PlacedUnitState :
        INetworkSerializable,
        IEquatable<PlacedUnitState>
    {
        public int UnitId;
        public ulong OwnerClientId;
        public int CellX;
        public int CellY;
        public int UnitType;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer)
            where T : IReaderWriter
        {
            serializer.SerializeValue(ref UnitId);
            serializer.SerializeValue(ref OwnerClientId);
            serializer.SerializeValue(ref CellX);
            serializer.SerializeValue(ref CellY);
            serializer.SerializeValue(ref UnitType);
        }

        public bool Equals(PlacedUnitState other)
        {
            return
                UnitId == other.UnitId &&
                OwnerClientId == other.OwnerClientId &&
                CellX == other.CellX &&
                CellY == other.CellY &&
                UnitType == other.UnitType;
        }
    }
}
