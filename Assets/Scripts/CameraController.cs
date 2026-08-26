using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;

public class CameraController : MonoBehaviour
{
    [Header("Map Size")]
    [SerializeField] private float mapWidth = 80f;
    [SerializeField] private float mapHeight = 20f;

    [Header("Bounds Offset")]
    [SerializeField] private float boundsOffsetX = 5f;
    [SerializeField] private float boundsOffsetY = 5f;

    [Header("Movement")]
    [SerializeField] private float smoothSpeed = 15f;

    [Header("Zoom")]
    [SerializeField] private float zoomSpeed = 0.01f;
    [SerializeField] private float zoomSmoothSpeed = 10f;

    [SerializeField] private float minZoom = 2f;
    [SerializeField] private float maxZoom = 6f;

    private UnityEngine.Camera cam;

    private Vector3 targetPosition;
    private Vector2 lastMousePosition;

    private float targetZoom;

    void Start()
    {
        cam = GetComponent<UnityEngine.Camera>();

        targetPosition = new Vector3(
            mapWidth / 2f,
            mapHeight / 2f,
            -10f
        );

        transform.position = targetPosition;

        targetZoom = cam.orthographicSize;
    }

    void Update()
    {
        HandleDrag();
        HandleZoom();

        ClampCamera();

        transform.position = Vector3.Lerp(
            transform.position,
            targetPosition,
            smoothSpeed * Time.deltaTime
        );

        cam.orthographicSize = Mathf.Lerp(
            cam.orthographicSize,
            targetZoom,
            zoomSmoothSpeed * Time.deltaTime
        );
    }

    void HandleDrag()
    {
        if (IsPointerOverUi())
            return;

        Vector2 mousePos = Mouse.current.position.ReadValue();

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            lastMousePosition = mousePos;
        }

        if (Mouse.current.leftButton.isPressed)
        {
            Vector2 delta = mousePos - lastMousePosition;

            float camHeight = cam.orthographicSize * 2f;
            float camWidth = camHeight * cam.aspect;

            float moveX = delta.x / Screen.width * camWidth;
            float moveY = delta.y / Screen.height * camHeight;

            targetPosition -= new Vector3(moveX, moveY, 0f);

            lastMousePosition = mousePos;
        }
    }

    void HandleZoom()
    {
        if (IsPointerOverUi())
            return;

        float scroll = Mouse.current.scroll.ReadValue().y;

        if (scroll == 0)
            return;

        targetZoom -= scroll * zoomSpeed;

        targetZoom = Mathf.Clamp(
            targetZoom,
            minZoom,
            maxZoom
        );
    }

    void ClampCamera()
    {
        float camHeight = targetZoom;
        float camWidth = camHeight * cam.aspect;

        targetPosition.x = Mathf.Clamp(
            targetPosition.x,
            camWidth - boundsOffsetX,
            mapWidth - camWidth + boundsOffsetX
        );

        targetPosition.y = Mathf.Clamp(
            targetPosition.y,
            camHeight - boundsOffsetY,
            mapHeight - camHeight + boundsOffsetY
        );
    }

    bool IsPointerOverUi()
    {
        return
            EventSystem.current != null &&
            EventSystem.current.IsPointerOverGameObject();
    }
}
