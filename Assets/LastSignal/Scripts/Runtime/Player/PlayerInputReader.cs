using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Processors;

namespace LastSignal
{
    [DefaultExecutionOrder(-200)]
    public sealed partial class PlayerInputReader : MonoBehaviour
    {
        [SerializeField] InputActionAsset actions;
        [NonSerialized] InputActionAsset instance;
        [NonSerialized] InputActionMap gameplay, ui;
        [NonSerialized] InputAction move, look, sprint, crouch, interact, pause, cancel;
        [NonSerialized] InputAction attack, aim, reload, inventory;
        [NonSerialized] InputAction meleeSlot, firearmSlot, quickMelee;
        public event Action MeleeSlotRequested, FirearmSlotRequested, QuickMeleeRequested;
        bool neutralRequired = true;
        public bool GameplayActive { get; private set; }
        public Vector2 Move { get; private set; }
        public Vector2 Look { get; private set; }
        // Describes this sample, not the current presentation device family.
        public bool LookUsesGamepad { get; private set; }
        readonly StickDeadzoneProcessor lookDeadzone = new StickDeadzoneProcessor { min = Audio.AudioPreferences.DefaultGamepadDeadzone, max = .95f };
        public void SetGamepadLookDeadzone(float value) => lookDeadzone.min =
            float.IsFinite(value) ? Mathf.Clamp(value, .15f, .4f) : Audio.AudioPreferences.DefaultGamepadDeadzone;

        Vector2 ReadLook(InputAction action)
        {
            LookUsesGamepad = action.activeControl?.device is Gamepad;
            // Read the selected control before its layout deadzone so the configured
            // radial deadzone is applied exactly once. Mouse keeps action delta semantics.
            if (LookUsesGamepad && action.activeControl is StickControl stick)
                return lookDeadzone.Process(stick.ReadUnprocessedValue(), stick);
            return action.ReadValue<Vector2>();
        }

        bool GamepadLookHeld(InputAction action)
        {
            foreach (var control in action.controls)
                if (control is StickControl stick && stick.device is Gamepad &&
                    lookDeadzone.Process(stick.ReadUnprocessedValue(), stick).sqrMagnitude > .001f) return true;
            return false;
        }
        public bool SprintHeld { get; private set; }
        public bool FireHeld { get; private set; }
        public bool AimHeld { get; private set; }

        public bool CrouchHeld { get; private set; }
        public event Action InteractRequested;
        public event Action CrouchRequested;
        public event Action PauseRequested;
        public event Action InventoryRequested;
        public event Action FocusLost;
        public event Action FirePressed;
        public event Action FireReleased;
        public event Action AimPressed;
        public event Action AimReleased;
        public event Action ReloadRequested;

        public InputActionAsset SourceAsset => actions;
        public bool ExternalUiOwner { get; set; }
        public event Action JournalRequested;
        public event Action SkipTutorialRequested;
        [NonSerialized] InputAction skipTutorial;
        [NonSerialized] InputAction journal;
        public void LoadBindingOverrides(string json)
        {
            if (!instance) return;
            bool active = GameplayActive;
            instance.Disable();
            if (!string.IsNullOrWhiteSpace(json))
                instance.LoadBindingOverridesFromJson(json);
            SetGameplay(active);
        }
        public void Configure(InputActionAsset source) => actions = source;

        void Awake() => InitializeInput();

        void InitializeInput()
        {
            if (instance) return;
            if (!actions) { Debug.LogError("Player input requires an InputActionAsset.", this); enabled = false; return; }
            instance = Instantiate(actions);
            gameplay = instance.FindActionMap("Player", true);
            ui = instance.FindActionMap("UI", true);
            move = gameplay.FindAction("Move", true);
            look = gameplay.FindAction("Look", true);
            sprint = gameplay.FindAction("Sprint", true);
            crouch = gameplay.FindAction("Crouch", true);
            interact = gameplay.FindAction("Interact", true);
            pause = gameplay.FindAction("Pause", true);
            cancel = ui.FindAction("Cancel", true);
            attack = gameplay.FindAction("Attack", true);
            aim = gameplay.FindAction("Aim", false); // May not exist in older asset versions
            reload = gameplay.FindAction("Reload", false);
            inventory = gameplay.FindAction("Inventory", false);
            skipTutorial = gameplay.FindAction("SkipTutorial", false);
            journal = gameplay.FindAction("Journal", false);
            meleeSlot = gameplay.FindAction("MeleeSlot", false);
            firearmSlot = gameplay.FindAction("FirearmSlot", false);
            quickMelee = gameplay.FindAction("QuickMelee", false);
        }

        void OnEnable()
        {
            // Script reloads can call OnEnable without Awake; action maps must belong
            // to a fresh clone, never to the Input System state from the old domain.
            if (!instance) InitializeInput();
            if (!instance) return;
            if (skipTutorial != null) skipTutorial.performed += OnSkipTutorial;
            if (journal != null) journal.performed += OnJournal;
            interact.performed += OnInteract;
            crouch.performed += OnCrouch;
            pause.performed += OnPause;
            if (inventory != null) inventory.performed += OnInventory;
            cancel.performed += OnPause;
            attack.performed += OnFirePressed;
            attack.canceled += OnFireReleased;
            if (aim != null) { aim.performed += OnAimPressed; aim.canceled += OnAimReleased; }
            if (reload != null) reload.performed += OnReload;
            if (meleeSlot != null) meleeSlot.performed += OnMeleeSlot;
            if (firearmSlot != null) firearmSlot.performed += OnFirearmSlot;
            if (quickMelee != null) quickMelee.performed += OnQuickMelee;
            SetGameplay(false);
        }

        void OnDisable()
        {
            if (!instance) return;
            if (skipTutorial != null) skipTutorial.performed -= OnSkipTutorial;
            skipTutorial = null;
            if (journal != null) journal.performed -= OnJournal;
            journal = null;
            interact.performed -= OnInteract;
            crouch.performed -= OnCrouch;
            pause.performed -= OnPause;
            if (inventory != null) inventory.performed -= OnInventory;
            cancel.performed -= OnPause;
            attack.performed -= OnFirePressed;
            attack.canceled -= OnFireReleased;
            if (aim != null) { aim.performed -= OnAimPressed; aim.canceled -= OnAimReleased; }
            if (reload != null) reload.performed -= OnReload;
            if (meleeSlot != null) meleeSlot.performed -= OnMeleeSlot;
            if (firearmSlot != null) firearmSlot.performed -= OnFirearmSlot;
            if (quickMelee != null) quickMelee.performed -= OnQuickMelee;
            instance.Disable();
            GameplayActive = false;
            Clear();
            Destroy(instance);
            instance = null;
            gameplay = ui = null;
            move = look = sprint = crouch = interact = pause = cancel = null;
            attack = aim = reload = inventory = meleeSlot = firearmSlot = quickMelee = null;
        }

        void OnDestroy() { if (instance) Destroy(instance); }

        public void SetGameplay(bool active)
        {
            GameplayActive = active && isActiveAndEnabled;
            Clear();
            neutralRequired = true;
            if (!instance) return;
            instance.Disable();
            if (GameplayActive) gameplay.Enable(); else ui.Enable();
        }
        void Clear()
        {
            Move = Look = Vector2.zero;
            LookUsesGamepad = false;
            SprintHeld = CrouchHeld = FireHeld = AimHeld = false;
        }
        void Update()
        {
            if (!GameplayActive) { Clear(); return; }
            // Require release after focus/menu transitions. Held keys cannot resume a stale intent.
            if (neutralRequired)
            {
                neutralRequired = move.ReadValue<Vector2>().sqrMagnitude > .001f ||
                    GamepadLookHeld(look) || (journal != null && journal.IsPressed()) || pause.IsPressed() || (reload != null && reload.IsPressed()) ||
                    sprint.IsPressed() || crouch.IsPressed() || interact.IsPressed() ||
                    attack.IsPressed() || (aim != null && aim.IsPressed()) || (inventory != null && inventory.IsPressed()) ||
                    (meleeSlot != null && meleeSlot.IsPressed()) || (firearmSlot != null && firearmSlot.IsPressed()) ||
                    (quickMelee != null && quickMelee.IsPressed());
                Clear();
                return;
            }
            Move = Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f);
            Look = ReadLook(look);
            SprintHeld = sprint.IsPressed();
            CrouchHeld = crouch.IsPressed();
            FireHeld = attack.IsPressed();
            AimHeld = aim != null && aim.IsPressed();
        }

        void OnMeleeSlot(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) MeleeSlotRequested?.Invoke(); }
        void OnFirearmSlot(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) FirearmSlotRequested?.Invoke(); }
        void OnQuickMelee(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) QuickMeleeRequested?.Invoke(); }
        void OnInteract(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) InteractRequested?.Invoke(); }
        void OnCrouch(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) CrouchRequested?.Invoke(); }
        void OnSkipTutorial(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) SkipTutorialRequested?.Invoke(); }
        void OnJournal(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) JournalRequested?.Invoke(); }
        void OnPause(InputAction.CallbackContext context)
        { if (!(ExternalUiOwner && context.action == cancel)) PauseRequested?.Invoke(); }
        void OnInventory(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) InventoryRequested?.Invoke(); }
        void OnFirePressed(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) FirePressed?.Invoke(); }
        void OnFireReleased(InputAction.CallbackContext _) { if (GameplayActive) FireReleased?.Invoke(); }
        void OnAimPressed(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) AimPressed?.Invoke(); }
        void OnAimReleased(InputAction.CallbackContext _) { if (GameplayActive) AimReleased?.Invoke(); }
        void OnReload(InputAction.CallbackContext _) { if (GameplayActive && !neutralRequired) ReloadRequested?.Invoke(); }
        public void NotifyFocusLost()
        {
            SetGameplay(false);
            FocusLost?.Invoke();
        }
        void OnApplicationFocus(bool focused) { if (!focused) NotifyFocusLost(); }
    }
}
