using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class BuildingSelectionUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera worldCamera;
    [SerializeField] private GameObject buildingWorkersPanel;
    [SerializeField] private BuildingWorkersUI buildingWorkersUI;
    [SerializeField] private WorkerPerformanceUI workerPerformanceUI;

    [Header("Selection")]
    [SerializeField] private LayerMask buildingRaycastMask = ~0;
    [SerializeField] private float maxRayDistance = 1000f;

    [Header("Worker Transfer Debug")]
    [SerializeField] private WorkerData selectedWorker;
    [SerializeField] private WorkerAssignment sourceBuilding;
    [SerializeField] private WorkerAssignment targetBuilding;

    private WorkerAssignment selectedBuilding;
    private ProductionBuildingPanel productionBuildingPanel;
    private TouchCameraPan touchCamera;

    private void OnEnable()
    {
        if (worldCamera == null)
        {
            worldCamera = Camera.main;
        }

        if (worldCamera != null)
        {
            touchCamera = worldCamera.GetComponent<TouchCameraPan>();
        }

        if (touchCamera != null)
        {
            touchCamera.WorldTapped += SelectBuildingAt;
        }
    }

    private void OnDisable()
    {
        if (touchCamera != null)
        {
            touchCamera.WorldTapped -= SelectBuildingAt;
        }
    }

    private void Start()
    {
        if (buildingWorkersUI == null && buildingWorkersPanel != null)
        {
            buildingWorkersUI = buildingWorkersPanel.GetComponent<BuildingWorkersUI>();
        }

        if (buildingWorkersUI != null)
        {
            buildingWorkersUI.OnWorkerSelected += HandleWorkerSelected;
            buildingWorkersUI.OnWorkerDetailsRequested += ShowWorkerPerformance;
        }

        if (buildingWorkersPanel != null)
        {
            productionBuildingPanel = buildingWorkersPanel.GetComponent<ProductionBuildingPanel>();
            buildingWorkersPanel.SetActive(false);
        }

        HideWorkerPerformance();
    }

    private void OnDestroy()
    {
        if (buildingWorkersUI != null)
        {
            buildingWorkersUI.OnWorkerSelected -= HandleWorkerSelected;
            buildingWorkersUI.OnWorkerDetailsRequested -= ShowWorkerPerformance;
        }
    }

    private void Update()
    {
        if (!TryGetPointerDown(out Vector2 screenPosition))
        {
            return;
        }

        if (IsPointerOverUI(screenPosition))
        {
            return;
        }

        SelectBuildingAt(screenPosition);
    }

    private bool TryGetPointerDown(out Vector2 position)
    {
        position = Vector2.zero;
        bool cameraHandlesTouch = touchCamera != null && touchCamera.isActiveAndEnabled;

#if ENABLE_INPUT_SYSTEM
        if (!cameraHandlesTouch &&
            Touchscreen.current != null &&
            Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            position = Touchscreen.current.primaryTouch.position.ReadValue();
            return true;
        }

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            position = Mouse.current.position.ReadValue();
            return true;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (!cameraHandlesTouch &&
            Input.touchCount > 0 &&
            Input.GetTouch(0).phase == TouchPhase.Began)
        {
            position = Input.GetTouch(0).position;
            return true;
        }

        if (Input.GetMouseButtonDown(0))
        {
            position = Input.mousePosition;
            return true;
        }
#endif

        return false;
    }

    private bool IsPointerOverUI(Vector2 position)
    {
        if (EventSystem.current == null)
        {
            return false;
        }

        var pointerData = new PointerEventData(EventSystem.current)
        {
            position = position
        };

        List<RaycastResult> results = new();
        EventSystem.current.RaycastAll(pointerData, results);

        foreach (var result in results)
        {
            if (!(result.module is UnityEngine.UI.GraphicRaycaster)) continue;
            // World-space status labels should not shield the building below.
            var canvas = result.gameObject.GetComponentInParent<Canvas>();
            if (canvas != null && canvas.rootCanvas.renderMode == RenderMode.WorldSpace &&
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(result.gameObject) == null)
                continue;
            return true;
        }

        return false;
    }

    private static bool IsBuilding(Transform target)
    {
        return target.GetComponentInParent<BuildingRepair>() != null ||
               target.GetComponentInParent<GardenProduction>() != null ||
               target.GetComponentInParent<WorkerAssignment>() != null ||
               target.GetComponentInParent<BuildingUpgrade>() != null;
    }

    private Transform FindBuilding(Ray ray)
    {
        Transform nearest = null;
        float limit = maxRayDistance;
        foreach (var hit in Physics.RaycastAll(ray, maxRayDistance, buildingRaycastMask))
        {
            if (hit.distance >= limit) continue;
            if (hit.collider is TerrainCollider)
            {
                limit = hit.distance;
                nearest = null;
            }
            else if (IsBuilding(hit.collider.transform))
            {
                nearest = hit.collider.transform;
                limit = hit.distance;
            }
        }

        // Roofs and upgraded models can extend beyond the original collider.
        // Test in model space so rotated buildings keep a tight selection area.
        foreach (var renderer in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!renderer.enabled || (buildingRaycastMask.value & (1 << renderer.gameObject.layer)) == 0 ||
                !renderer.bounds.IntersectRay(ray, out float entry) || entry >= limit)
                continue;
            var model = renderer.transform;
            if (!IsBuilding(model)) continue;
            var inverse = model.worldToLocalMatrix;
            var localRay = new Ray(inverse.MultiplyPoint3x4(ray.origin), inverse.MultiplyVector(ray.direction));
            if (!renderer.localBounds.IntersectRay(localRay, out float distance)) continue;
            float depth = Vector3.Distance(ray.origin, model.TransformPoint(localRay.GetPoint(distance)));
            if (depth >= limit) continue;
            limit = depth;
            nearest = model;
        }

        return nearest;
    }

    private void SelectBuildingAt(Vector2 position)
    {
        if (worldCamera == null)
        {
            return;
        }

        Ray ray = worldCamera.ScreenPointToRay(position);
        Transform target = FindBuilding(ray);

        if (target != null)
        {
            // Ruined buildings open the panel in repair mode.
            BuildingRepair repair = target.GetComponentInParent<BuildingRepair>();

            if (repair != null && !repair.IsRepaired)
            {
                ShowRepairPanel(repair);
                return;
            }

            GardenProduction production = target.GetComponentInParent<GardenProduction>();
            if (production != null && productionBuildingPanel != null)
            {
                if (selectedWorker == null)
                {
                    ShowProductionPanel(production);
                }

                return;
            }

            WorkerAssignment building = target.GetComponentInParent<WorkerAssignment>();
            if (building != null)
            {
                SelectBuilding(building);
                return;
            }

            var upgrade = target.GetComponentInParent<BuildingUpgrade>();
            if (upgrade != null && selectedWorker == null)
            {
                ShowBuildingPanel(null);
                buildingWorkersUI?.SetUpgradeOnly(upgrade);
                return;
            }
        }

        ClosePanel();
    }

    public void SelectBuilding(WorkerAssignment building)
    {
        if (building == null)
        {
            return;
        }

        // SCRUM-19: Transfer selected worker
        // when a destination building is clicked.
        if (selectedWorker != null)
        {
            SelectTransferTarget(building);
            return;
        }

        ShowBuildingPanel(building);
    }

    private void ShowProductionPanel(GardenProduction production)
    {
        HideWorkerPerformance();
        selectedBuilding = null;
        buildingWorkersPanel.SetActive(true);
        productionBuildingPanel.Show(production);
    }

    private void ShowBuildingPanel(WorkerAssignment building)
    {
        HideWorkerPerformance();
        productionBuildingPanel?.Clear();
        selectedBuilding = building;

        if (buildingWorkersPanel != null)
        {
            buildingWorkersPanel.SetActive(true);
        }

        if (buildingWorkersUI != null)
        {
            buildingWorkersUI.SetBuilding(building);
        }
    }

    private void ShowRepairPanel(BuildingRepair repair)
    {
        if (selectedWorker != null)
        {
            Debug.LogWarning(
                "Cannot move a worker to a ruined building. " +
                "Repair it first.",
                this
            );
            return;
        }

        HideWorkerPerformance();
        productionBuildingPanel?.Clear();
        selectedBuilding = null;

        if (buildingWorkersPanel != null)
        {
            buildingWorkersPanel.SetActive(true);
        }

        if (buildingWorkersUI != null)
        {
            buildingWorkersUI.SetRuinedBuilding(repair);
        }
    }

    private void ShowWorkerPerformance(WorkerData worker)
    {
        if (worker == null || workerPerformanceUI == null || buildingWorkersPanel == null)
        {
            return;
        }

        CancelTransfer();
        workerPerformanceUI.SetWorker(worker);
        buildingWorkersPanel.SetActive(false);
        workerPerformanceUI.gameObject.SetActive(true);
    }

    private void HideWorkerPerformance()
    {
        if (workerPerformanceUI != null)
        {
            workerPerformanceUI.gameObject.SetActive(false);
        }
    }

    private void HandleWorkerSelected(WorkerData worker)
    {
        if (worker == null)
        {
            return;
        }

        WorkerAssignment currentBuilding = WorkerAssignment.GetWorkerBuilding(worker);

        if (currentBuilding == null)
        {
            Debug.LogWarning(
                $"{worker.WorkerName}: Source building not found!",
                this
            );

            CancelTransfer();
            return;
        }

        selectedWorker = worker;
        sourceBuilding = currentBuilding;
        targetBuilding = null;

        Debug.Log(
            $"Transfer started: {worker.WorkerName} " +
            $"from {sourceBuilding.name}. Select a destination building.",
            this
        );
    }

    private void SelectTransferTarget(WorkerAssignment building)
    {
        if (selectedWorker == null || sourceBuilding == null)
        {
            CancelTransfer();
            return;
        }

        if (building == sourceBuilding)
        {
            Debug.LogWarning(
                "Cannot transfer a worker to the same building.",
                this
            );

            return;
        }

        targetBuilding = building;
        TransferSelectedWorker();
    }

    // SCRUM-19: Transfer worker between buildings.
    private void TransferSelectedWorker()
    {
        if (selectedWorker == null ||
            sourceBuilding == null ||
            targetBuilding == null)
        {
            CancelTransfer();
            return;
        }

        // Verify that the worker is still assigned
        // to the original building.
        if (!sourceBuilding.ContainsWorker(selectedWorker))
        {
            Debug.LogWarning(
                $"{selectedWorker.WorkerName}: Worker is no longer " +
                $"assigned to {sourceBuilding.name}.",
                this
            );

            CancelTransfer();
            return;
        }

        // Do not remove the worker if the target is full.
        if (!targetBuilding.HasAvailableSlot)
        {
            Debug.LogWarning(
                $"{targetBuilding.name}: No available worker slots! " +
                $"({targetBuilding.AssignedWorkerCount}/" +
                $"{targetBuilding.MaxWorkerSlots})",
                this
            );

            targetBuilding = null;
            return;
        }

        ApiClient api = FindFirstObjectByType<ApiClient>();
        if (api != null)
        {
            if (!api.CanSendPlayerAction) return;
            WorkerAssignment destination = targetBuilding;
            api.TransferWorker(selectedWorker.WorkerKey, destination.AssignmentKey, () =>
            {
                if (this != null && isActiveAndEnabled && destination != null)
                    ShowBuildingPanel(destination);
            });
            CancelTransfer();
            return;
        }

        WorkerData workerToMove = selectedWorker;
        WorkerAssignment originalBuilding = sourceBuilding;
        WorkerAssignment destinationBuilding = targetBuilding;

        // Remove worker from the source only after validation.
        bool removed = originalBuilding.RemoveWorker(workerToMove);

        if (!removed)
        {
            Debug.LogWarning(
                $"Failed to remove {workerToMove.WorkerName} " +
                $"from {originalBuilding.name}.",
                this
            );

            CancelTransfer();
            return;
        }

        bool added = destinationBuilding.AddWorker(workerToMove);

        if (!added)
        {
            // Restore the original assignment if the target rejected the worker.
            bool restored = originalBuilding.AddWorker(workerToMove);
            if (!restored)
            {
                Debug.LogError(
                    $"Transfer failed and could not restore {workerToMove.WorkerName} " +
                    $"to {originalBuilding.name}.",
                    this
                );
            }

            CancelTransfer();
            return;
        }

        Debug.Log(
            $"Worker transferred successfully: " +
            $"{workerToMove.WorkerName} from " +
            $"{originalBuilding.name} to {destinationBuilding.name}.",
            this
        );

        CancelTransfer();
        ShowBuildingPanel(destinationBuilding);
    }

    public void CancelTransfer()
    {
        selectedWorker = null;
        sourceBuilding = null;
        targetBuilding = null;
    }

    public void ClosePanel()
    {
        HideWorkerPerformance();
        CancelTransfer();

        selectedBuilding = null;
        if (buildingWorkersPanel != null)
        {
            buildingWorkersPanel.SetActive(false);
        }
    }
}