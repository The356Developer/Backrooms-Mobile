using StarterAssets;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Handles player interaction with room doors.
/// When looking at a door within range, displays "[E] OPEN DOOR" / "[E] CLOSE DOOR" (or mobile TAP)
/// and toggles the door on interaction.
/// </summary>
[DisallowMultipleComponent]
public class PlayerDoorInteraction : MonoBehaviour
{
    public static PlayerDoorInteraction Instance { get; private set; }

    [Header("Interaction Settings")]
    [Tooltip("Maximum interaction distance in metres.")]
    public float interactDistance = 2.65f;
    [Tooltip("Maximum angle between view direction and door for prompt to show.")]
    [Range(20f, 120f)] public float facingAngle = 58f;

    private FirstPersonController fpc;
    private Camera playerCam;
    private VentHUD hud;
    private bool tapped;

    private BackroomsDoor currentTargetDoor;

    private void Awake()
    {
        Instance = this;
        fpc = GetComponent<FirstPersonController>();
    }

    private void OnEnable()
    {
        VentHUD.OnActionPressed += HandleTap;
    }

    private void OnDisable()
    {
        VentHUD.OnActionPressed -= HandleTap;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void HandleTap()
    {
        if (Time.timeScale > 0f) tapped = true;
    }

    private void Update()
    {
        if (PlayerVentController.IsInVent || PlayerLockerController.IsInLocker)
        {
            currentTargetDoor = null;
            return;
        }

        if (PauseMenuController.IsPaused || GameOverController.IsGameOver || VictoryController.IsGameWon)
        {
            currentTargetDoor = null;
            return;
        }

        if (playerCam == null)
        {
            playerCam = Camera.main;
            if (playerCam == null) return;
        }

        if (hud == null) hud = VentHUD.GetOrCreate();

        // Check if player is already targeting a locker, vent, or pickup
        PlayerLockerController lockerCtrl = PlayerLockerController.Instance;
        if (lockerCtrl != null && lockerCtrl.FindUsableLocker() != null)
        {
            currentTargetDoor = null;
            return;
        }

        if (PlayerInventory.Instance != null && PlayerInventory.Instance.CurrentTargetPickup != null)
        {
            currentTargetDoor = null;
            return;
        }

        if (hud != null && (hud.CurrentMode == VentHUD.PromptMode.Enter || hud.CurrentMode == VentHUD.PromptMode.Leave))
        {
            currentTargetDoor = null;
            return;
        }

        currentTargetDoor = FindTargetDoor();

        bool interact = ConsumeInteract();

        if (currentTargetDoor != null)
        {
            hud.SetPrompt(currentTargetDoor.IsOpen ? VentHUD.PromptMode.CloseDoor : VentHUD.PromptMode.OpenDoor);

            if (interact)
            {
                // Terrifying Night Door Ambush:
                // Only triggers when player is strictly inside a house at night opening a closed door
                // AND Agatha is physically waiting right outside that specific door!
                bool isNight = Level94DayNightCycle.IsNightActive;
                bool isClosed = !currentTargetDoor.IsOpen;
                bool isInside = Level94HouseTeleporter.IsPlayerInsideAnyHouse()
                    || IsPositionInsideHouse(currentTargetDoor.transform.parent, transform.position);

                if (isNight && isClosed && isInside && AgathaAI.Instance != null && AgathaAI.Instance.IsWaitingOutsideDoor(currentTargetDoor))
                {
                    currentTargetDoor.Open(autoClose: false, stayOpenTime: 12f);
                    AgathaAI.Instance.TriggerDoorAmbushAtNight(currentTargetDoor);
                    return;
                }

                currentTargetDoor.Toggle();
                if (isNight && isClosed)
                {
                    PlayerNoiseEmitter.EmitNoise(currentTargetDoor.transform.position, 10f);
                }
            }
        }
        else if (hud != null && (hud.CurrentMode == VentHUD.PromptMode.OpenDoor || hud.CurrentMode == VentHUD.PromptMode.CloseDoor))
        {
            hud.SetPrompt(VentHUD.PromptMode.None);
        }
    }

    private static bool IsPositionInsideHouse(Transform house, Vector3 worldPos)
    {
        return Level94HouseTeleporter.IsPointStrictlyInsideHouse(house, worldPos);
    }

    private bool ConsumeInteract()
    {
        bool pressed = tapped;
        tapped = false;

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.eKey.wasPressedThisFrame) pressed = true;

        Gamepad gp = Gamepad.current;
        if (gp != null && gp.buttonWest.wasPressedThisFrame) pressed = true;

        return pressed;
    }

    private BackroomsDoor FindTargetDoor()
    {
        Vector3 eyePos = playerCam.transform.position;
        Vector3 lookDir = playerCam.transform.forward;

        BackroomsDoor best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < BackroomsDoor.AllDoors.Count; i++)
        {
            BackroomsDoor door = BackroomsDoor.AllDoors[i];
            if (door == null) continue;

            Vector3 doorCenter = door.transform.position + Vector3.up * 1.15f;
            float dist = Vector3.Distance(eyePos, doorCenter);
            if (dist > interactDistance) continue;

            Vector3 toDoor = (doorCenter - eyePos).normalized;
            float angle = Vector3.Angle(lookDir, toDoor);
            if (angle > facingAngle) continue;

            // Ensure wall does not block line of sight to the door
            if (Physics.Raycast(eyePos, toDoor, out RaycastHit hit, dist - 0.15f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform != door.transform && !hit.transform.IsChildOf(door.transform) && !hit.transform.IsChildOf(transform))
                {
                    string hitName = hit.transform.name.ToLowerInvariant();
                    if (!hitName.Contains("door") && !hitName.Contains("handle") && !hitName.Contains("latch"))
                    {
                        continue;
                    }
                }
            }

            if (dist < bestDist)
            {
                bestDist = dist;
                best = door;
            }
        }

        return best;
    }
}
