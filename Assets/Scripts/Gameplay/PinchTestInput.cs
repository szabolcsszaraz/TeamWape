#if UNITY_EDITOR
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class PinchTestInput : MonoBehaviour
{
    private Camera gameplayCamera;
    private Touchscreen virtualScreen;
    private bool running;
    private int nextTouchId = 1;

    private void OnEnable()
    {
        gameplayCamera = GetComponent<Camera>();
        virtualScreen = InputSystem.AddDevice<Touchscreen>();
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        running = false;

        if (virtualScreen != null && virtualScreen.added)
        {
            InputSystem.RemoveDevice(virtualScreen);
        }
    }

    private void Update()
    {
        if (!running && Keyboard.current != null &&
            Keyboard.current.pKey.wasPressedThisFrame)
        {
            StartCoroutine(PlayGesture());
        }
    }

    private IEnumerator PlayGesture()
    {
        running = true;
        Rect view = gameplayCamera.pixelRect;
        Vector2 center = view.center;
        Vector2 spacing = Vector2.right * (view.width * 0.1f);

        int firstId = nextTouchId++;
        int secondId = nextTouchId++;

        SendTouch(firstId, TouchPhase.Began, center - spacing);
        SendTouch(secondId, TouchPhase.Began, center + spacing);
        yield return new WaitForSecondsRealtime(1.5f);
        LogSize("Start");

        SendTouch(firstId, TouchPhase.Moved, center - spacing * 2f);
        SendTouch(secondId, TouchPhase.Moved, center + spacing * 2f);
        yield return new WaitForSecondsRealtime(1.5f);
        LogSize("Spread");

        Vector2 firstPosition = center - spacing * 0.5f;
        Vector2 secondPosition = center + spacing * 0.5f;
        SendTouch(firstId, TouchPhase.Moved, firstPosition);
        SendTouch(secondId, TouchPhase.Moved, secondPosition);
        yield return new WaitForSecondsRealtime(1.5f);
        LogSize("Pinch");

        SendTouch(secondId, TouchPhase.Ended, secondPosition);
        yield return new WaitForSecondsRealtime(1.5f);
        LogSize("Second finger lifted");

        firstPosition += spacing;
        SendTouch(firstId, TouchPhase.Moved, firstPosition);
        yield return new WaitForSecondsRealtime(1.5f);
        LogSize("One-finger drag");

        SendTouch(firstId, TouchPhase.Ended, firstPosition);
        running = false;
    }

    private void SendTouch(int id, TouchPhase phase, Vector2 position)
    {
        InputSystem.QueueStateEvent(virtualScreen, new TouchState
        {
            touchId = id,
            phase = phase,
            position = position
        });
    }

    private void LogSize(string step)
    {
        Debug.Log($"{step}: camera size = {gameplayCamera.orthographicSize:F2}", this);
    }
}
#endif