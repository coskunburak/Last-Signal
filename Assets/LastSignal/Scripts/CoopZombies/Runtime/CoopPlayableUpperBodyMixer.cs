using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LastSignal.CoopZombies.Runtime
{
    public enum UpperBodyClipKind : byte
    {
        None = 0,
        Reload = 1,
        MeleeBash = 2,
        Roar = 3,
        Swipe = 4
    }

    /// <summary>
    /// S035B zero-GC Playables API upper-body AvatarMask mixer for 1P weapons and boss rigs.
    /// Drives deterministic crossfades (reload, melee bash, roar, swipe) without AnimatorController
    /// transition graphs, and explicitly destroys its PlayableGraph in OnDestroy().
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopPlayableUpperBodyMixer : MonoBehaviour
    {
        [SerializeField] private Animator _animator;
        [SerializeField] private AvatarMask _upperBodyMask;
        [SerializeField] private AnimationClip _reloadClip;
        [SerializeField] private AnimationClip _meleeBashClip;
        [SerializeField] private AnimationClip _roarClip;
        [SerializeField] private AnimationClip _swipeClip;
        [SerializeField, Min(0f)] private float _defaultCrossfadeSeconds = 0.12f;
        [SerializeField, Min(0f)] private float _defaultFadeOutSeconds = 0.10f;

        private PlayableGraph _graph;
        private AnimationPlayableOutput _output;
        private AnimationLayerMixerPlayable _layerMixer;
        private AnimationMixerPlayable _upperBodyMixer;
        private AnimatorControllerPlayable _baseControllerPlayable;
        private readonly AnimationClipPlayable[] _clipSlots = new AnimationClipPlayable[2];
        private readonly AnimationClip[] _boundClips = new AnimationClip[2];

        private int _activeSlot = -1;
        private float _slotCrossfadeDuration;
        private float _slotCrossfadeElapsed;
        private float _currentLayerWeight;
        private float _startLayerWeight;
        private float _targetLayerWeight;
        private float _layerFadeDuration;
        private float _layerFadeElapsed;
        private float _activeClipDuration;
        private float _activeClipElapsed;
        private bool _activeClipLoops;
        private bool _hasBaseController;
        private int _lastTickFrame = -1;

        public bool IsGraphValid => _graph.IsValid();
        public bool IsUpperBodyActive => _currentLayerWeight > 0.0001f || _targetLayerWeight > 0f;
        public float CurrentLayerWeight => _currentLayerWeight;
        public UpperBodyClipKind ActiveClipKind { get; private set; }
        public AnimationClip ActiveClip => _activeSlot >= 0 ? _boundClips[_activeSlot] : null;
        public AvatarMask UpperBodyMask => _upperBodyMask;
        public int PlayRequestCount { get; private set; }

        private void Awake()
        {
            if (_animator == null)
                _animator = GetComponent<Animator>();

            if (_animator != null)
                EnsureGraphInitialized();
        }

        private void Update()
        {
            if (_lastTickFrame != Time.frameCount)
                TickMixer(Time.deltaTime);
        }

        private void OnDestroy()
        {
            DestroyGraph();
        }

        public void ConfigureClips(
            AnimationClip reload,
            AnimationClip meleeBash,
            AnimationClip roar,
            AnimationClip swipe,
            AvatarMask upperBodyMask = null)
        {
            _reloadClip = reload;
            _meleeBashClip = meleeBash;
            _roarClip = roar;
            _swipeClip = swipe;
            if (upperBodyMask != null)
                SetAvatarMask(upperBodyMask);
        }

        public void SetAvatarMask(AvatarMask mask)
        {
            _upperBodyMask = mask;
            if (_graph.IsValid() && _layerMixer.IsValid() && _upperBodyMask != null)
                _layerMixer.SetLayerMaskFromAvatarMask(1, _upperBodyMask);
        }

        public bool EnsureGraphInitialized()
        {
            if (_graph.IsValid())
                return true;

            if (_animator == null)
                _animator = GetComponent<Animator>();

            if (_animator == null)
                return false;

            _graph = PlayableGraph.Create("CoopPlayableUpperBodyMixer");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

            _layerMixer = AnimationLayerMixerPlayable.Create(_graph, 2);
            _upperBodyMixer = AnimationMixerPlayable.Create(_graph, 2);

            if (_animator.runtimeAnimatorController != null)
            {
                _baseControllerPlayable = AnimatorControllerPlayable.Create(_graph, _animator.runtimeAnimatorController);
                _graph.Connect(_baseControllerPlayable, 0, _layerMixer, 0);
                _layerMixer.SetInputWeight(0, 1f);
                _hasBaseController = true;
            }
            else
            {
                _hasBaseController = false;
                _layerMixer.SetInputWeight(0, 0f);
            }

            _graph.Connect(_upperBodyMixer, 0, _layerMixer, 1);
            _layerMixer.SetLayerAdditive(1, false);
            _layerMixer.SetInputWeight(1, 0f);

            if (_upperBodyMask != null)
                _layerMixer.SetLayerMaskFromAvatarMask(1, _upperBodyMask);

            _output = AnimationPlayableOutput.Create(_graph, "UpperBodyAnimation", _animator);
            _output.SetSourcePlayable(_layerMixer);
            _graph.Play();
            return true;
        }

        public bool PlayAction(UpperBodyClipKind kind, float crossfadeSeconds = -1f, bool loop = false)
        {
            AnimationClip clip = ResolveClip(kind);
            if (clip == null)
                return false;

            return CrossfadeToClip(clip, crossfadeSeconds, loop, kind);
        }

        public bool PlayReload(float crossfadeSeconds = -1f)
        {
            return PlayAction(UpperBodyClipKind.Reload, crossfadeSeconds, loop: false);
        }

        public bool PlayMeleeBash(float crossfadeSeconds = -1f)
        {
            return PlayAction(UpperBodyClipKind.MeleeBash, crossfadeSeconds, loop: false);
        }

        public bool PlayRoar(float crossfadeSeconds = -1f)
        {
            return PlayAction(UpperBodyClipKind.Roar, crossfadeSeconds, loop: false);
        }

        public bool PlaySwipe(float crossfadeSeconds = -1f)
        {
            return PlayAction(UpperBodyClipKind.Swipe, crossfadeSeconds, loop: false);
        }

        public bool CrossfadeToClip(
            AnimationClip clip,
            float crossfadeSeconds = -1f,
            bool loop = false,
            UpperBodyClipKind kind = UpperBodyClipKind.None)
        {
            if (clip == null || !EnsureGraphInitialized())
                return false;

            float fade = crossfadeSeconds >= 0f ? crossfadeSeconds : _defaultCrossfadeSeconds;
            int targetSlot = ResolveTargetSlot(clip);
            int previousSlot = _activeSlot;

            if (_boundClips[targetSlot] != clip || !_clipSlots[targetSlot].IsValid())
            {
                if (_clipSlots[targetSlot].IsValid())
                {
                    _upperBodyMixer.DisconnectInput(targetSlot);
                    _clipSlots[targetSlot].Destroy();
                }

                AnimationClipPlayable clipPlayable = AnimationClipPlayable.Create(_graph, clip);
                clipPlayable.SetApplyFootIK(false);
                clipPlayable.SetApplyPlayableIK(false);
                clipPlayable.SetTime(0.0);
                clipPlayable.SetSpeed(1.0);
                _graph.Connect(clipPlayable, 0, _upperBodyMixer, targetSlot);
                _clipSlots[targetSlot] = clipPlayable;
                _boundClips[targetSlot] = clip;
            }
            else
            {
                _clipSlots[targetSlot].SetTime(0.0);
                _clipSlots[targetSlot].SetSpeed(1.0);
            }

            _activeSlot = targetSlot;
            ActiveClipKind = kind;
            _activeClipDuration = Mathf.Max(0.01f, clip.length);
            _activeClipElapsed = 0f;
            _activeClipLoops = loop;
            PlayRequestCount++;

            bool hasOtherSlot = previousSlot >= 0 && previousSlot != targetSlot && _clipSlots[previousSlot].IsValid();
            if (!hasOtherSlot || fade <= 0f)
            {
                _upperBodyMixer.SetInputWeight(targetSlot, 1f);
                if (hasOtherSlot)
                    _upperBodyMixer.SetInputWeight(previousSlot, 0f);
                _slotCrossfadeDuration = 0f;
                _slotCrossfadeElapsed = 0f;
            }
            else
            {
                _upperBodyMixer.SetInputWeight(targetSlot, 0f);
                _upperBodyMixer.SetInputWeight(previousSlot, 1f);
                _slotCrossfadeDuration = fade;
                _slotCrossfadeElapsed = 0f;
            }

            StartLayerFade(1f, fade);
            return true;
        }

        public void StopUpperBody(float fadeOutSeconds = -1f)
        {
            if (!_graph.IsValid())
                return;

            float fade = fadeOutSeconds >= 0f ? fadeOutSeconds : _defaultFadeOutSeconds;
            StartLayerFade(0f, fade);
        }

        public void TickMixer(float deltaTime)
        {
            _lastTickFrame = Time.frameCount;

            if (!_graph.IsValid())
                return;

            float dt = deltaTime > 0f ? deltaTime : 0f;

            if (_slotCrossfadeDuration > 0f && _activeSlot >= 0)
            {
                _slotCrossfadeElapsed += dt;
                float t = Mathf.Clamp01(_slotCrossfadeElapsed / _slotCrossfadeDuration);
                int prevSlot = 1 - _activeSlot;
                _upperBodyMixer.SetInputWeight(_activeSlot, t);
                if (_clipSlots[prevSlot].IsValid())
                    _upperBodyMixer.SetInputWeight(prevSlot, 1f - t);

                if (t >= 1f)
                    _slotCrossfadeDuration = 0f;
            }

            if (_activeSlot >= 0 && !_activeClipLoops && _targetLayerWeight > 0f)
            {
                _activeClipElapsed += dt;
                if (_activeClipElapsed >= _activeClipDuration)
                    StartLayerFade(0f, _defaultFadeOutSeconds);
            }

            if (_layerFadeDuration > 0f)
            {
                _layerFadeElapsed += dt;
                float t = Mathf.Clamp01(_layerFadeElapsed / _layerFadeDuration);
                _currentLayerWeight = Mathf.Lerp(_startLayerWeight, _targetLayerWeight, t);
                ApplyLayerWeights(_currentLayerWeight);
                if (t >= 1f)
                    _layerFadeDuration = 0f;
            }
            else if (Mathf.Abs(_currentLayerWeight - _targetLayerWeight) > 0.0001f)
            {
                _currentLayerWeight = _targetLayerWeight;
                ApplyLayerWeights(_currentLayerWeight);
            }

            if (_currentLayerWeight <= 0.0001f && _targetLayerWeight <= 0f)
                ActiveClipKind = UpperBodyClipKind.None;

            _graph.Evaluate(dt);
        }

        public void DestroyGraph()
        {
            if (_graph.IsValid())
                _graph.Destroy();

            _clipSlots[0] = default;
            _clipSlots[1] = default;
            _boundClips[0] = null;
            _boundClips[1] = null;
            _layerMixer = default;
            _upperBodyMixer = default;
            _baseControllerPlayable = default;
            _output = default;
            _graph = default;

            _activeSlot = -1;
            _slotCrossfadeDuration = 0f;
            _slotCrossfadeElapsed = 0f;
            _currentLayerWeight = 0f;
            _startLayerWeight = 0f;
            _targetLayerWeight = 0f;
            _layerFadeDuration = 0f;
            _layerFadeElapsed = 0f;
            _activeClipDuration = 0f;
            _activeClipElapsed = 0f;
            _activeClipLoops = false;
            _hasBaseController = false;
            ActiveClipKind = UpperBodyClipKind.None;
        }

        private int ResolveTargetSlot(AnimationClip clip)
        {
            if (_activeSlot < 0)
                return 0;

            if (_boundClips[_activeSlot] == clip)
                return _activeSlot;

            return 1 - _activeSlot;
        }

        private AnimationClip ResolveClip(UpperBodyClipKind kind)
        {
            switch (kind)
            {
                case UpperBodyClipKind.Reload:
                    return _reloadClip;
                case UpperBodyClipKind.MeleeBash:
                    return _meleeBashClip;
                case UpperBodyClipKind.Roar:
                    return _roarClip;
                case UpperBodyClipKind.Swipe:
                    return _swipeClip;
                default:
                    return null;
            }
        }

        private void StartLayerFade(float targetWeight, float duration)
        {
            _startLayerWeight = _currentLayerWeight;
            _targetLayerWeight = Mathf.Clamp01(targetWeight);

            if (duration <= 0f)
            {
                _layerFadeDuration = 0f;
                _layerFadeElapsed = 0f;
                _currentLayerWeight = _targetLayerWeight;
                ApplyLayerWeights(_currentLayerWeight);
                return;
            }

            _layerFadeDuration = duration;
            _layerFadeElapsed = 0f;
        }

        private void ApplyLayerWeights(float upperWeight)
        {
            if (!_layerMixer.IsValid())
                return;

            _layerMixer.SetInputWeight(0, _hasBaseController ? 1f : 0f);
            _layerMixer.SetInputWeight(1, Mathf.Clamp01(upperWeight));
        }
    }
}
