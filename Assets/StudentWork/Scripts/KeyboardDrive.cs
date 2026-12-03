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
    ///   F (hold)         go faster: walking, running and backing up are all sped up
    ///   R                return to the starting position
    /// It attaches itself to the DigiPhant Controls object when Play starts, in any scene, and
    /// feeds the Test sliders. Pressing a key switches the input to Test sliders; switch back to
    /// Camera in the panel when you want body tracking again. Delete this file to remove it.
    /// </summary>
    public class KeyboardDrive : MonoBehaviour
    {
        const float BoostFactor = 3;

        DigiPhantLocomotion locomotion;
        DigiPhantController controller;
        BoneControl trunkControl;
        bool driving;
        // Trunk1 through Trunk7. Lift the base and open the curled tip so it points up.
        static readonly float[] TrunkLiftAngles = { -88f, -9f, -19f, -10f, -9f, -42f, -70f };
        float lowerTrunkAt;
        bool trunkLifting;
        bool boosting;
        float walkSpeed, runSpeed, backwardSpeed;   // the speeds before boosting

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
                        break;
                    }
            Debug.Log("Keyboard drive (temporary): W/S forward/back, A/D turn, Shift run, Space raises the trunk, hold F to go faster, R returns to start.");
        }

        /// <summary>Scale the elephant's speeds up while F is held; put them back when it's released.</summary>
        void Boost(bool on)
        {
            if (on == boosting || !locomotion) return;
            boosting = on;
            if (on)
            {
                walkSpeed = locomotion.walkSpeed;
                runSpeed = locomotion.runSpeed;
                backwardSpeed = locomotion.backwardSpeed;
                locomotion.walkSpeed *= BoostFactor;
                locomotion.runSpeed *= BoostFactor;
                locomotion.backwardSpeed *= BoostFactor;
            }
            else
            {
                locomotion.walkSpeed = walkSpeed;
                locomotion.runSpeed = runSpeed;
                locomotion.backwardSpeed = backwardSpeed;
            }
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !locomotion || !controller) return;

            float forward = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0)
                          - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0);
            float turn = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0)
                       - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0);

            if (trunkControl?.keyboardJointAngles != null)
            {
                if (controller.inputMode != InputMode.TestSliders)
                    ClearTrunkLift();
                else if (trunkLifting && Time.time >= lowerTrunkAt)
                {
                    trunkControl.testValue = 0;
                    trunkLifting = false;
                }
                else if (!trunkLifting && Mathf.Abs(trunkControl.current) < .015f)
                    ClearTrunkLift();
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
                trunkControl.keyboardJointAngles = TrunkLiftAngles;
                trunkControl.testValue = 1f;
                lowerTrunkAt = Time.time + .65f;
                trunkLifting = true;
            }

            // Works with body tracking too: it only scales the speeds.
            Boost(keyboard.fKey.isPressed);

            if (keyboard.rKey.wasPressedThisFrame) locomotion.ResetPosition();
        }

        void ClearTrunkLift()
        {
            if (trunkControl?.keyboardJointAngles == null) return;
            trunkControl.keyboardJointAngles = null;
            trunkControl.testValue = 0;
            trunkLifting = false;
        }

        void OnDisable()
        {
            Boost(false);
            ClearTrunkLift();
        }
    }
}
#endif
