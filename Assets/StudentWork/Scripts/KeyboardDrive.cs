#if UNITY_EDITOR
using DigiPhant;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ABA
{
    /// <summary>
    /// TEMPORARY test helper (Editor only): drive the elephant with the keyboard in Play mode.
    ///   W / Up arrow     forward (hold Shift to run)
    ///   S / Down arrow   backward
    ///   A, D / arrows    turn left / right
    ///   Space            raise the trunk high, then return it
    ///   R                return to the starting position
    /// It attaches itself to the DigiPhant Controls object when Play starts, in any scene, and
    /// feeds the Test sliders. Pressing a key switches the input to Test sliders; switch back to
    /// Camera in the panel when you want body tracking again. Delete this file to remove it.
    /// </summary>
    public class KeyboardDrive : MonoBehaviour
    {
        DigiPhantLocomotion locomotion;
        DigiPhantController controller;
        BoneControl trunkControl;
        bool driving;
        Vector3 restTrunkAxis;
        float restTrunkDegrees;
        float returnTrunkSweepAt;
        float restoreTrunkSweepAt;
        bool trunkSweepReturning;
        bool trunkSweepRestoring;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Attach()
        {
            if (!Application.isPlaying) return;
            var found = FindAnyObjectByType<DigiPhantLocomotion>();
            if (found && !found.GetComponent<KeyboardDrive>()) found.gameObject.AddComponent<KeyboardDrive>();
        }

        // Also attach when scripts recompile during Play, or when Play starts without a domain reload.
        [UnityEditor.InitializeOnLoadMethod]
        static void WatchPlayMode()
        {
            UnityEditor.EditorApplication.update -= Attach;
            UnityEditor.EditorApplication.update += Attach;
        }

        void Awake()
        {
            locomotion = GetComponent<DigiPhantLocomotion>();
            controller = GetComponent<DigiPhantController>();
            if (controller.controls != null)
                foreach (var control in controller.controls)
                    if (control != null && control.label == "Trunk curl")
                    {
                        trunkControl = control;
                        restTrunkAxis = control.localAxis;
                        restTrunkDegrees = control.degrees;
                        break;
                    }
            Debug.Log("Keyboard drive (temporary): W/S forward/back, A/D turn, Shift run, Space raises the trunk, R returns to start.");
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !locomotion || !controller) return;

            float forward = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0)
                          - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0);
            float turn = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0)
                       - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0);

            if (trunkSweepReturning && Time.time >= returnTrunkSweepAt)
            {
                if (trunkControl != null) trunkControl.testValue = 0;
                trunkSweepReturning = false;
                trunkSweepRestoring = true;
                restoreTrunkSweepAt = Time.time + .65f;
            }
            if (trunkSweepRestoring && Time.time >= restoreTrunkSweepAt)
            {
                if (trunkControl != null)
                {
                    trunkControl.localAxis = restTrunkAxis;
                    trunkControl.degrees = restTrunkDegrees;
                }
                trunkSweepRestoring = false;
            }

            if (forward != 0 || turn != 0)
            {
                if (controller.inputMode != InputMode.TestSliders)
                {
                    controller.inputMode = InputMode.TestSliders;
                    Debug.Log("Keyboard drive switched input to Test sliders. Choose Camera in the panel to go back to tracking.");
                }
                locomotion.enableLocomotion = true;
                // Below the run threshold walks; Shift runs.
                locomotion.testForward = forward > 0 ? (keyboard.shiftKey.isPressed ? 1f : .6f) : forward;
                locomotion.testSteering = turn;
                driving = true;
            }
            else if (driving)
            {
                locomotion.testForward = locomotion.testSteering = 0;
                driving = false;
            }

            if (keyboard.spaceKey.wasPressedThisFrame && trunkControl != null)
            {
                if (controller.inputMode != InputMode.TestSliders)
                    controller.inputMode = InputMode.TestSliders;
                locomotion.enableLocomotion = true;
                trunkControl.localAxis = restTrunkAxis;
                trunkControl.degrees = -Mathf.Max(restTrunkDegrees * 2f, 24f);
                trunkControl.testValue = 1f;
                returnTrunkSweepAt = Time.time + .75f;
                trunkSweepRestoring = false;
                trunkSweepReturning = true;
            }

            if (keyboard.rKey.wasPressedThisFrame) locomotion.ResetPosition();
        }
    }
}
#endif
