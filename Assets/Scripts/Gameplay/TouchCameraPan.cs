using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.UI;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class TouchCameraPan : MonoBehaviour
{
    private const float MinOrthographicSize = 1f;
    private const float MaxOrthographicSize = 8f;
    private const float SettleTolerance = 0.001f;
    private const float DragThresholdFraction = 0.0125f;
    private const float MinDragThresholdPixels = 6f;
    private const double MaxTapDuration = 0.35;

    [SerializeField] private BoxCollider panBounds;

    [Header("Smoothing")]
    [SerializeField, Min(0.001f)] private float panHalfLife = 0.045f;
    [SerializeField, Min(0.001f)] private float zoomHalfLife = 0.06f;

    private readonly Dictionary<Finger, bool> touchStartedOverUi = new();
    private readonly List<RaycastResult> uiHits = new();

    private Camera gameplayCamera;
    private Plane groundPlane;

    private Finger panFinger;
    private Vector2 previousScreenPosition;
    private Vector3 targetPosition;
    private bool canTap;
    private bool dragging;

    private Finger firstPinchFinger;
    private Finger secondPinchFinger;
    private float previousPinchDistance;
    private float targetZoomSize;
    private bool zoomIsSettling;

    public event Action<Vector2> WorldTapped;

    private void Awake()
    {
        gameplayCamera = GetComponent<Camera>();
        gameplayCamera.orthographicSize = Mathf.Clamp(
            gameplayCamera.orthographicSize,
            MinOrthographicSize,
            MaxOrthographicSize
        );

        if (panBounds == null)
        {
            Debug.LogWarning("TouchCameraPan: Assign the Pan Bounds box.", this);
            return;
        }

        Vector3 boundsCenter = panBounds.transform.TransformPoint(panBounds.center);
        groundPlane = new Plane(Vector3.up, boundsCenter);
    }

    private void OnEnable()
    {
        targetPosition = ClampPanPosition(transform.position);
        transform.position = targetPosition;
        zoomIsSettling = false;

        EnhancedTouchSupport.Enable();
    }

    private void OnDisable()
    {
        touchStartedOverUi.Clear();
        ResetGestures();
        EnhancedTouchSupport.Disable();
    }

    private void Update()
    {
        Touch firstTouch = default;
        Touch secondTouch = default;
        Touch? releasedTap = null;
        int touchCount = 0;
        bool hasUiTouch = false;

        foreach (Touch touch in Touch.activeTouches)
        {
            if (!touch.inProgress)
            {
                touchStartedOverUi.Remove(touch.finger);

                if (touch.phase == TouchPhase.Ended &&
                    touch.finger == panFinger &&
                    canTap &&
                    !dragging)
                {
                    releasedTap = touch;
                }

                continue;
            }

            hasUiTouch |= StartedOverUi(touch);

            touchCount++;
            switch (touchCount)
            {
                case 1:
                    firstTouch = touch;
                    break;
                case 2:
                    secondTouch = touch;
                    break;
            }
        }

        if (hasUiTouch)
        {
            ResetGestures();
            targetPosition = transform.position;
            zoomIsSettling = false;
            return;
        }

        switch (touchCount)
        {
            case 0:
                touchStartedOverUi.Clear();
                ResetGestures();

                if (releasedTap.HasValue)
                {
                    CompleteTap(releasedTap.Value);
                }

                break;
            case 1:
                ResetPinch();
                Pan(firstTouch);
                break;
            case 2:
                ResetPan();
                Zoom(firstTouch, secondTouch);
                break;
            default:
                ResetGestures();
                break;
        }
    }

    private void CompleteTap(Touch touch)
    {
        Vector2 position = touch.screenPosition;

        if (touch.time - touch.startTime > MaxTapDuration ||
            ReachedDragThreshold(position - touch.startScreenPosition) ||
            IsOverUi(position))
        {
            return;
        }

        WorldTapped?.Invoke(position);
    }

    private bool ReachedDragThreshold(Vector2 displacement)
    {
        float threshold = Mathf.Max(
            MinDragThresholdPixels,
            gameplayCamera.pixelHeight * DragThresholdFraction
        );
        return displacement.sqrMagnitude >= threshold * threshold;
    }

    private bool StartedOverUi(Touch touch)
    {
        if (touch.began || !touchStartedOverUi.TryGetValue(touch.finger, out bool startedOverUi))
        {
            startedOverUi = IsOverUi(touch.startScreenPosition);
            touchStartedOverUi[touch.finger] = startedOverUi;
        }

        return startedOverUi;
    }

    private bool IsOverUi(Vector2 screenPosition)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return false;
        }

        var pointer = new PointerEventData(eventSystem)
        {
            position = screenPosition
        };

        uiHits.Clear();
        eventSystem.RaycastAll(pointer, uiHits);

        foreach (RaycastResult hit in uiHits)
        {
            if (hit.module is not GraphicRaycaster)
            {
                continue;
            }

            Canvas canvas = hit.gameObject.GetComponentInParent<Canvas>();

            // Let passive world-space labels pass through to the map.
            if (canvas != null && canvas.rootCanvas.renderMode == RenderMode.WorldSpace &&
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.gameObject) == null &&
                ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit.gameObject) == null &&
                ExecuteEvents.GetEventHandler<IDragHandler>(hit.gameObject) == null)
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void LateUpdate()
    {
        float deltaTime = Time.unscaledDeltaTime;
        Vector3 position = transform.position;

        if ((targetPosition - position).sqrMagnitude <= SettleTolerance * SettleTolerance)
        {
            transform.position = targetPosition;
        }
        else
        {
            transform.position = Vector3.Lerp(
                position,
                targetPosition,
                GetSmoothingFactor(deltaTime, panHalfLife)
            );
        }

        if (!zoomIsSettling)
        {
            return;
        }

        float zoomSize = Mathf.Lerp(
            gameplayCamera.orthographicSize,
            targetZoomSize,
            GetSmoothingFactor(deltaTime, zoomHalfLife)
        );

        if (Mathf.Abs(targetZoomSize - zoomSize) <= SettleTolerance)
        {
            zoomSize = targetZoomSize;
            zoomIsSettling = false;
        }

        gameplayCamera.orthographicSize = zoomSize;
    }

    private static float GetSmoothingFactor(float deltaTime, float halfLife)
    {
        return 1f - Mathf.Pow(0.5f, deltaTime / Mathf.Max(0.001f, halfLife));
    }

    private void Pan(Touch touch)
    {
        Vector2 screenPosition = touch.screenPosition;

        if (panFinger != touch.finger || touch.began)
        {
            panFinger = touch.finger;
            previousScreenPosition = screenPosition;
            canTap = touch.began;
            dragging = false;

            if (canTap)
            {
                targetPosition = transform.position;
                zoomIsSettling = false;
            }

            return;
        }

        if (!dragging && !ReachedDragThreshold(screenPosition - previousScreenPosition))
        {
            return;
        }

        dragging = true;

        if (panBounds == null)
        {
            return;
        }

        Ray previousRay = gameplayCamera.ScreenPointToRay(previousScreenPosition);
        previousScreenPosition = screenPosition;
        Ray currentRay = gameplayCamera.ScreenPointToRay(screenPosition);

        if (!groundPlane.Raycast(previousRay, out float previousDistance) ||
            !groundPlane.Raycast(currentRay, out float currentDistance))
        {
            return;
        }

        Vector3 movement = previousRay.GetPoint(previousDistance)
            - currentRay.GetPoint(currentDistance);
        movement.y = 0f;

        targetPosition = ClampPanPosition(targetPosition + movement);
    }

    private Vector3 ClampPanPosition(Vector3 requestedPosition)
    {
        if (panBounds == null)
        {
            return requestedPosition;
        }

        Ray centerRay = gameplayCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!groundPlane.Raycast(centerRay, out float distance))
        {
            return transform.position;
        }

        Vector3 requestedFocus = centerRay.GetPoint(distance)
            + (requestedPosition - transform.position);
        Transform boundsTransform = panBounds.transform;
        Vector3 localFocus = boundsTransform.InverseTransformPoint(requestedFocus);
        Vector3 halfSize = panBounds.size * 0.5f;
        Vector3 min = panBounds.center - halfSize;
        Vector3 max = panBounds.center + halfSize;

        localFocus.x = Mathf.Clamp(localFocus.x, min.x, max.x);
        localFocus.z = Mathf.Clamp(localFocus.z, min.z, max.z);

        Vector3 correction = boundsTransform.TransformPoint(localFocus) - requestedFocus;
        correction.y = 0f;
        return requestedPosition + correction;
    }

    private void Zoom(Touch firstTouch, Touch secondTouch)
    {
        // Keep the distance positive if the two touch positions overlap.
        float distance = Mathf.Max(
            1f,
            Vector2.Distance(firstTouch.screenPosition, secondTouch.screenPosition)
        );

        if (firstPinchFinger != firstTouch.finger ||
            secondPinchFinger != secondTouch.finger ||
            firstTouch.began ||
            secondTouch.began)
        {
            firstPinchFinger = firstTouch.finger;
            secondPinchFinger = secondTouch.finger;
            previousPinchDistance = distance;
            targetPosition = transform.position;
            return;
        }

        if (distance == previousPinchDistance)
        {
            return;
        }

        float baseZoomSize = zoomIsSettling
            ? targetZoomSize
            : gameplayCamera.orthographicSize;
        float requestedSize = baseZoomSize * (previousPinchDistance / distance);

        previousPinchDistance = distance;
        targetZoomSize = Mathf.Clamp(requestedSize, MinOrthographicSize, MaxOrthographicSize);
        zoomIsSettling = true;
    }

    private void ResetGestures()
    {
        ResetPan();
        ResetPinch();
    }

    private void ResetPan()
    {
        panFinger = null;
        canTap = false;
        dragging = false;
    }

    private void ResetPinch()
    {
        firstPinchFinger = null;
        secondPinchFinger = null;
    }

    private void OnDrawGizmosSelected()
    {
        if (panBounds == null)
        {
            return;
        }

        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color previousColor = Gizmos.color;

        Gizmos.matrix = panBounds.transform.localToWorldMatrix;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(panBounds.center, panBounds.size);

        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }
}