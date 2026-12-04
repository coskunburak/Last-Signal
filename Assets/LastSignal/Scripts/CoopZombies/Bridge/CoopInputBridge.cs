using System;
using LastSignal.CoopZombies.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// Optional bridge adapting LastSignal.PlayerInputReader into Co-op Zombies combat without
    /// breaking direct New Input System controls when PlayerInputReader is absent in a scene.
    /// </summary>
    public sealed class CoopInputBridge : MonoBehaviour
    {
        [SerializeField] private PlayerInputReader _inputReader;
        [SerializeField] private CoopPlayerController _playerController;
        [SerializeField] private bool _syncGameplayWithCursorLock = true;

        private bool _lastGameplaySynced;
        private bool _hasSyncedOnce;

        public bool HasActiveReader => _inputReader != null && _inputReader.isActiveAndEnabled && _inputReader.GameplayActive;
        public Vector2 Move => HasActiveReader ? _inputReader.Move : Vector2.zero;
        public Vector2 Look => HasActiveReader ? _inputReader.Look : Vector2.zero;
        public bool SprintHeld => HasActiveReader && _inputReader.SprintHeld;
        public bool FireHeld => HasActiveReader && _inputReader.FireHeld;
        public bool AimHeld => HasActiveReader && _inputReader.AimHeld;

        public event Action FirePressed;
        public event Action FireReleased;
        public event Action ReloadRequested;
        public event Action MeleeSlotRequested;
        public event Action FirearmSlotRequested;
        public event Action QuickMeleeRequested;

        public void ConfigureEditorInput(UnityEngine.Object inputActionsAsset)
        {
            if (_inputReader == null)
                _inputReader = GetComponent<PlayerInputReader>() ?? gameObject.AddComponent<PlayerInputReader>();

            if (inputActionsAsset is InputActionAsset asset)
                _inputReader.Configure(asset);

            if (_playerController == null)
                _playerController = GetComponent<CoopPlayerController>();
        }

        public void BindReader(PlayerInputReader reader)
        {
            if (_inputReader == reader)
                return;

            Unsubscribe();
            _inputReader = reader;
            Subscribe();
        }

        private void Awake()
        {
            if (_inputReader == null)
                _inputReader = GetComponent<PlayerInputReader>();
            if (_playerController == null)
                _playerController = GetComponent<CoopPlayerController>();
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void Update()
        {
            if (_inputReader != null && _playerController != null && _syncGameplayWithCursorLock)
            {
                bool wantGameplay = _playerController.CursorLocked;
                if (!_hasSyncedOnce || wantGameplay != _lastGameplaySynced)
                {
                    _inputReader.SetGameplay(wantGameplay);
                    _lastGameplaySynced = wantGameplay;
                    _hasSyncedOnce = true;
                }
            }

            if (_playerController != null)
                _playerController.SetExternalQuickMeleeInputActive(HasActiveReader);
        }

        private void OnDisable()
        {
            Unsubscribe();
            if (_playerController != null)
                _playerController.SetExternalQuickMeleeInputActive(false);
            _hasSyncedOnce = false;
        }

        private void Subscribe()
        {
            if (_inputReader == null)
                return;

            _inputReader.FirePressed += HandleFirePressed;
            _inputReader.FireReleased += HandleFireReleased;
            _inputReader.ReloadRequested += HandleReloadRequested;
            _inputReader.MeleeSlotRequested += HandleMeleeSlotRequested;
            _inputReader.FirearmSlotRequested += HandleFirearmSlotRequested;
            _inputReader.QuickMeleeRequested += HandleQuickMeleeRequested;
        }

        private void Unsubscribe()
        {
            if (_inputReader == null)
                return;

            _inputReader.FirePressed -= HandleFirePressed;
            _inputReader.FireReleased -= HandleFireReleased;
            _inputReader.ReloadRequested -= HandleReloadRequested;
            _inputReader.MeleeSlotRequested -= HandleMeleeSlotRequested;
            _inputReader.FirearmSlotRequested -= HandleFirearmSlotRequested;
            _inputReader.QuickMeleeRequested -= HandleQuickMeleeRequested;
        }

        private void HandleFirePressed() => FirePressed?.Invoke();
        private void HandleFireReleased() => FireReleased?.Invoke();
        private void HandleReloadRequested() => ReloadRequested?.Invoke();
        private void HandleMeleeSlotRequested() => MeleeSlotRequested?.Invoke();
        private void HandleFirearmSlotRequested() => FirearmSlotRequested?.Invoke();

        private void HandleQuickMeleeRequested()
        {
            if (_playerController != null)
                _playerController.RequestQuickMelee();
            QuickMeleeRequested?.Invoke();
        }
    }
}
