using System;
using System.Collections.Generic;
using Eflatun.SceneReference;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    [Serializable]
    public sealed class ArenaMapCatalogEntry
    {
        [SerializeField] private ArenaMapId _mapId = ArenaMapId.AshCreek;
        [SerializeField] private string _displayName = "Ash Creek";
        [SerializeField] private SceneReference _sceneReference = new SceneReference();
        [SerializeField] private ArenaFogMood _fogMood = ArenaFogMood.AshCreekIndustrial;
        [SerializeField] private int _recommendedMaxPlayers = 4;

        public ArenaMapId MapId => _mapId;
        public string DisplayName => _displayName;
        public SceneReference SceneReference => _sceneReference;
        public ArenaFogMood FogMood => _fogMood;
        public int RecommendedMaxPlayers => _recommendedMaxPlayers;

        public ArenaMapCatalogEntry()
        {
        }

        public ArenaMapCatalogEntry(
            ArenaMapId mapId,
            string displayName,
            SceneReference sceneReference,
            ArenaFogMood fogMood,
            int recommendedMaxPlayers = 4)
        {
            _mapId = mapId;
            _displayName = displayName;
            _sceneReference = sceneReference ?? new SceneReference();
            _fogMood = fogMood;
            _recommendedMaxPlayers = recommendedMaxPlayers > 0 ? recommendedMaxPlayers : 4;
        }
    }

    /// <summary>
    /// GUID-safe multi-map catalog binding <see cref="ArenaMapId"/> values to <see cref="SceneReference"/>
    /// assets and <see cref="ArenaFogMood"/> atmosphere metadata.
    /// </summary>
    [CreateAssetMenu(fileName = "CoopArenaMapCatalog", menuName = "Last Signal/Co-op Zombies/Arena Map Catalog")]
    public sealed class CoopArenaMapCatalog : ScriptableObject
    {
        private const int MapCount = 3;

        [SerializeField] private List<ArenaMapCatalogEntry> _entries = new List<ArenaMapCatalogEntry>();

        private readonly ArenaMapCatalogEntry[] _lookupByMapId = new ArenaMapCatalogEntry[MapCount];
        private bool _lookupReady;

        public IReadOnlyList<ArenaMapCatalogEntry> Entries
        {
            get
            {
                EnsureDefaultsAndLookup();
                return _entries;
            }
        }

        private void Reset()
        {
            _entries.Clear();
            EnsureDefaults();
            RebuildLookup();
        }

        private void OnEnable()
        {
            EnsureDefaults();
            RebuildLookup();
        }

        private void OnValidate()
        {
            EnsureDefaults();
            RebuildLookup();
        }

        public bool TryGetEntry(ArenaMapId mapId, out ArenaMapCatalogEntry entry)
        {
            EnsureDefaultsAndLookup();

            int index = (int)mapId;
            if ((uint)index < (uint)_lookupByMapId.Length)
            {
                entry = _lookupByMapId[index];
                return entry != null;
            }

            entry = null;
            return false;
        }

        public ArenaMapCatalogEntry GetEntryOrNull(ArenaMapId mapId)
        {
            return TryGetEntry(mapId, out ArenaMapCatalogEntry entry) ? entry : null;
        }

        public bool TryResolveScenePath(ArenaMapId mapId, out string scenePath)
        {
            if (TryGetEntry(mapId, out ArenaMapCatalogEntry entry)
                && entry.SceneReference != null
                && entry.SceneReference.TryGetPath(out scenePath))
            {
                return true;
            }

            scenePath = null;
            return false;
        }

        public bool TryResolveSceneName(ArenaMapId mapId, out string sceneName)
        {
            if (TryGetEntry(mapId, out ArenaMapCatalogEntry entry)
                && entry.SceneReference != null
                && entry.SceneReference.TryGetName(out sceneName))
            {
                return true;
            }

            sceneName = null;
            return false;
        }

        public bool TryResolveSceneGuid(ArenaMapId mapId, out string sceneGuid)
        {
            if (TryGetEntry(mapId, out ArenaMapCatalogEntry entry)
                && entry.SceneReference != null
                && entry.SceneReference.UnsafeReason != SceneReferenceUnsafeReason.Empty)
            {
                sceneGuid = entry.SceneReference.Guid;
                return true;
            }

            sceneGuid = null;
            return false;
        }

        public ArenaFogMood ResolveFogMood(ArenaMapId mapId)
        {
            if (TryGetEntry(mapId, out ArenaMapCatalogEntry entry))
                return entry.FogMood;

            return AcousticOcclusionAndRoutingDomain.GetDefaultFogMood(mapId);
        }

        public void SetEntry(ArenaMapCatalogEntry entry)
        {
            if (entry == null)
                return;

            EnsureDefaults();

            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i] != null && _entries[i].MapId == entry.MapId)
                {
                    _entries[i] = entry;
                    RebuildLookup();
                    return;
                }
            }

            _entries.Add(entry);
            RebuildLookup();
        }

        private void EnsureDefaultsAndLookup()
        {
            if (!_lookupReady)
            {
                EnsureDefaults();
                RebuildLookup();
            }
        }

        private void EnsureDefaults()
        {
            if (_entries.Count > 0)
                return;

            _entries.Add(new ArenaMapCatalogEntry(
                ArenaMapId.AshCreek,
                "Ash Creek",
                new SceneReference(),
                AcousticOcclusionAndRoutingDomain.GetDefaultFogMood(ArenaMapId.AshCreek),
                4));
            _entries.Add(new ArenaMapCatalogEntry(
                ArenaMapId.PineRidgeMill,
                "Pine Ridge Mill",
                new SceneReference(),
                AcousticOcclusionAndRoutingDomain.GetDefaultFogMood(ArenaMapId.PineRidgeMill),
                4));
            _entries.Add(new ArenaMapCatalogEntry(
                ArenaMapId.BlackwaterClinic,
                "Blackwater Clinic",
                new SceneReference(),
                AcousticOcclusionAndRoutingDomain.GetDefaultFogMood(ArenaMapId.BlackwaterClinic),
                4));
        }

        private void RebuildLookup()
        {
            for (int i = 0; i < _lookupByMapId.Length; i++)
                _lookupByMapId[i] = null;

            for (int i = 0; i < _entries.Count; i++)
            {
                ArenaMapCatalogEntry entry = _entries[i];
                if (entry == null)
                    continue;

                int index = (int)entry.MapId;
                if ((uint)index < (uint)_lookupByMapId.Length)
                    _lookupByMapId[index] = entry;
            }

            _lookupReady = true;
        }
    }
}
