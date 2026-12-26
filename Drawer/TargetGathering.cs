using System.Collections.Generic;
using EFT.Interactive;
using UnityEngine;
using Native = Il2CppSystem.Collections.Generic;

namespace BreakoutOutlines.Drawer
{
    public partial class LootOutlineController
    {
        private void GatherTarget(GameObject go, Vector3 playerPos, float range, bool expandToPrefabRoot, bool isContainer, bool isBody = false, Vector3? worldPosOverride = null,
            EFT.InventoryLogic.Item looseItem = null)
        {
            int id = go.GetInstanceID();
            _activeThisTick.Add(id);

            Vector3 worldPos = worldPosOverride ?? go.transform.position;
            float distanceSqr = (playerPos - worldPos).sqrMagnitude;
            if (distanceSqr > range * range) return;
            if (!_rendererCache.TryGetValue(id, out var cached))
            {
                bool blocked = _failRetryAt.TryGetValue(id, out float retryAt) && Time.realtimeSinceStartup < retryAt;
                if (!_pendingCacheIds.Contains(id) && !blocked)
                {
                    _pendingCacheIds.Add(id);
                    _cacheQueue.Enqueue(new PendingCache
                    {
                        Go = go,
                        ExpandToPrefabRoot = expandToPrefabRoot,
                        IsBody = isBody,
                        InstanceId = id,
                    });
                }

                return;
            }

            MeshEntry[] drawEntries = cached.Entries;
            Bounds drawBounds = cached.Bounds;
            if (cached.ExpandedToParent)
            {
                _expandedRendererScratch.Clear();
                Bounds nearbyBounds = default;
                bool hasNearbyBounds = false;
                bool excludedParentRenderer = false;
                float rangeSqr = range * range;
                Transform targetTransform = go.transform;

                for (int i = 0; i < cached.Entries.Length; i++)
                {
                    var entry = cached.Entries[i];
                    Renderer renderer = entry.Rend != null ? entry.Rend : entry.Smr;
                    if (renderer == null)
                    {
                        excludedParentRenderer = true;
                        continue;
                    }

                    Transform rendererTransform = renderer.transform;
                    bool belongsToTarget = rendererTransform == targetTransform || rendererTransform.IsChildOf(targetTransform);
                    var bounds = renderer.bounds;
                    if (!belongsToTarget && (bounds.ClosestPoint(playerPos) - playerPos).sqrMagnitude > rangeSqr)
                    {
                        excludedParentRenderer = true;
                        continue;
                    }

                    _expandedRendererScratch.Add(entry);
                    if (hasNearbyBounds) nearbyBounds.Encapsulate(bounds);
                    else
                    {
                        nearbyBounds = bounds;
                        hasNearbyBounds = true;
                    }
                }

                if (excludedParentRenderer)
                {
                    if (_expandedRendererScratch.Count == 0)
                        return;
                    drawEntries = cached.GetNearbyEntries(_expandedRendererScratch);
                    drawBounds = nearbyBounds;
                }
            }

            if (!isContainer)
            {
                Vector3 s = drawBounds.size;
                float largest = Mathf.Max(s.x, Mathf.Max(s.y, s.z));

                if (largest < MinItemSize) return;
            }

            float distance = Mathf.Sqrt(distanceSqr);
            float fade = ComputeFade(distance, range);

            if (Plugin.DebugLogging.Value && isContainer && !isBody)
                TraceContainerFade(id, go, worldPos, distance, fade, drawEntries, cached.ExpandedToParent);

            var target = new DrawObject(id, drawEntries, isContainer, drawBounds, fade, worldPos, isBody);
            if (looseItem != null && !isContainer && !isBody)
            {
                if (!ReferenceEquals(cached.LooseItem, looseItem))
                {
                    cached.LooseItem = looseItem;
                    cached.NativeQuestItem = looseItem.QuestItem;
                }

                var wishlist = _gameWorld.MainPlayer.Profile?.WishlistManager;
                cached.Wishlisted = wishlist != null && wishlist.IsInWishlist(looseItem.TemplateId, false, out _);
                target.LooseLoot = cached;
            }

            _drawObjectsScratch.Add(target);
        }

        private readonly Native.List<Renderer> _renderers = new();
        private readonly Native.List<LODGroup> _lodGroups = new();
        private readonly Native.List<LootableContainer> _containers = new();
        private readonly HashSet<Renderer> _lod0 = new();
        private readonly HashSet<Renderer> _lowerLods = new();
        private readonly List<Renderer> _selected = new();
        private readonly List<MeshEntry> _entries = new();

        private void SelectRenderers(GameObject go, bool includeInactive, LootableContainer self)
        {
            // Read each group once. A renderer shared across levels wins if any group uses it at LOD0.
            go.GetComponentsInChildren(includeInactive, _lodGroups);
            int groupCount = _lodGroups.Count;
            for (int i = 0; i < groupCount; i++)
            {
                var group = _lodGroups[i];
                if (group == null) continue;
                var levels = group.GetLODs();
                if (levels == null) continue;
                for (int level = 0; level < levels.Length; level++)
                {
                    var renderers = levels[level].renderers;
                    if (renderers == null) continue;
                    var set = level == 0 ? _lod0 : _lowerLods;
                    for (int j = 0; j < renderers.Length; j++)
                    {
                        var renderer = renderers[j];
                        if (renderer != null) set.Add(renderer);
                    }
                }
            }

            // When a container has nested containers, keep only its own meshes.
            if (self != null) go.GetComponentsInChildren(true, _containers);
            bool hasNestedContainers = _containers.Count > 1;
            go.GetComponentsInChildren(includeInactive, _renderers);
            int count = _renderers.Count;
            for (int i = 0; i < count; i++)
            {
                var renderer = _renderers[i];
                if (renderer == null) continue;
                if (_lod0.Count > 0 && _lowerLods.Contains(renderer) && !_lod0.Contains(renderer)) continue;
                if (hasNestedContainers && renderer.GetComponentInParent<LootableContainer>() != self) continue;
                _selected.Add(renderer);
            }
        }

        private RendererData CollectRenderers(GameObject go, bool expandToPrefabRoot, bool isBody)
        {
            try
            {
                var self = expandToPrefabRoot ? go.GetComponent<LootableContainer>() : null;
                SelectRenderers(go, !expandToPrefabRoot, self);
                var target = go.transform;
                var source = target;
                if (expandToPrefabRoot && go.activeInHierarchy && !HasOwnDrawerMesh(go, _selected))
                    source = ExpandToParent(source, self);

                return BuildRendererData(source, isBody, source != target);
            }
            finally
            {
                _entries.Clear();
                _selected.Clear();
                _renderers.Clear();
                _containers.Clear();
                _lodGroups.Clear();
                _lod0.Clear();
                _lowerLods.Clear();
            }
        }

        private Transform ExpandToParent(Transform target, LootableContainer self)
        {
            const int MaxParentChildren = 12;
            const int MaxWalkUpLevels = 2;
            var source = target;
            var parent = target.parent;
            for (int level = 0; level < MaxWalkUpLevels && parent != null; level++, parent = parent.parent)
            {
                if (level > 0 && parent.childCount > MaxParentChildren) break;
                parent.GetComponentsInChildren(false, _renderers);
                int count = _renderers.Count;
                if (count <= _selected.Count || count > RootExpansionRendererCap) break;

                if (self != null)
                {
                    parent.GetComponentsInChildren(true, _containers);
                    if (HasForeignContainer(self, _containers))
                    {
                        // A shared parent ends the search. Add only this container's sibling meshes.
                        int originalCount = _selected.Count;
                        for (int i = 0; i < count; i++)
                        {
                            var renderer = _renderers[i];
                            if (renderer != null && !renderer.transform.IsChildOf(target) && RendererBelongsTo(renderer, self, _containers))
                                _selected.Add(renderer);
                        }

                        return _selected.Count > originalCount ? parent : source;
                    }
                }

                _selected.Clear();
                for (int i = 0; i < count; i++) _selected.Add(_renderers[i]);
                source = parent;
            }

            return source;
        }

        private RendererData BuildRendererData(Transform source, bool isBody, bool expandedToParent)
        {
            Bounds combined = default;
            var sourceRoot = source.root;

            foreach (var r in _selected)
            {
                if (r == null) continue;

                if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null) continue;

                    _entries.Add(new MeshEntry(smr, source, sourceRoot));
                }
                else
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null) continue;
                    var mesh = mf.sharedMesh;
                    if (mesh == null) continue;
                    _entries.Add(new MeshEntry(mesh, r.transform, r.gameObject.layer, r, source, sourceRoot));
                }

                if (_entries.Count == 1) combined = r.bounds;
                else combined.Encapsulate(r.bounds);
            }

            return new RendererData(_entries.ToArray(), combined, isBody, expandedToParent);
        }

        private static bool HasForeignContainer(LootableContainer self, Native.List<LootableContainer> containers)
        {
            int count = containers.Count;
            for (int i = 0; i < count; i++)
            {
                var c = containers[i];
                if (c != null && c != self && !c.transform.IsChildOf(self.transform)) return true;
            }
            return false;
        }

        // Gives every renderer under a shared parent exactly one owner
        private static bool RendererBelongsTo(Renderer renderer, LootableContainer self, Native.List<LootableContainer> containers)
        {
            var owner = renderer.GetComponentInParent<LootableContainer>();
            if (owner != null) return owner == self;

            // Loose sibling mesh
            Bounds bounds = renderer.bounds;
            Vector3 selfPos = self.transform.position;
            float selfGap = bounds.SqrDistance(selfPos);
            if (selfGap > MaxSiblingMeshGapSqr) return false;

            float selfCenter = (bounds.center - selfPos).sqrMagnitude;
            int selfId = self.GetInstanceID();
            int count = containers.Count;
            for (int i = 0; i < count; i++)
            {
                var c = containers[i];
                if (c == null || c == self) continue;

                Vector3 pos = c.transform.position;
                float gap = bounds.SqrDistance(pos);
                if (gap > selfGap) continue;
                if (gap < selfGap) return false;

                float center = (bounds.center - pos).sqrMagnitude;
                if (center < selfCenter || (center == selfCenter && c.GetInstanceID() < selfId)) return false;
            }

            return true;
        }

        private const float MaxSiblingMeshGapSqr = 0.75f * 0.75f;

        // Debug
        private void TraceContainerFade(int id, GameObject go, Vector3 worldPos, float distance, float fade,
                                       MeshEntry[] entries, bool expandedToParent)
        {
            LootableContainer targetContainer = go.GetComponent<LootableContainer>();

            int foreignCount = 0;
            string firstForeignName = null;
            int firstForeignId = 0;
            if (expandedToParent)
            {
                for (int i = 0; i < entries.Length; i++)
                {
                    Renderer renderer = entries[i].Smr != null ? (Renderer)entries[i].Smr : entries[i].Rend;
                    if (renderer == null) continue;

                    LootableContainer owner = renderer.transform.GetComponentInParent<LootableContainer>();
                    if (owner == null) continue;

                    bool belongsToTarget = targetContainer != null
                        ? owner == targetContainer || owner.transform.IsChildOf(targetContainer.transform)
                        : owner.transform.IsChildOf(go.transform);
                    if (belongsToTarget) continue;

                    foreignCount++;
                    if (firstForeignName == null)
                    {
                        firstForeignName = owner.gameObject.name;
                        firstForeignId = owner.gameObject.GetInstanceID();
                    }
                }
            }

            bool fadeChanged = !_lastLoggedFade.TryGetValue(id, out float previous)
                               || Mathf.Abs(previous - fade) >= 0.08f;
            bool newForeignCapture = foreignCount > 0 && _loggedForeignCapture.Add($"{id}:{firstForeignId}");
            if (!fadeChanged && !newForeignCapture) return;

            _lastLoggedFade[id] = fade;

            string suspicious = distance > 3f && fade > 0.75f ? " SUSPICIOUS" : string.Empty;
            string foreign = foreignCount > 0
                ? $" foreign={foreignCount} firstForeign='{firstForeignName}' owner={firstForeignId}"
                : string.Empty;

            Plugin.LogSource?.LogInfo($"[BreakoutOutline][CONTAINER FADE] '{go.name}' id={id} " + $"pos=({worldPos.x:F1},{worldPos.y:F1},{worldPos.z:F1}) distance={distance:F2} "
                                      + $"range={_passRange:F2} fade={fade:F2} entries={entries.Length} expanded={expandedToParent}"
                                      + foreign + suspicious);
        }

        private const string DrawerTemplateId = "578f87b7245977356274f2cd";

        private static bool HasOwnDrawerMesh(GameObject target, List<Renderer> renderers)
        {
            var container = target.GetComponent<LootableContainer>();
            var rootItem = container?.ItemOwner?.RootItem;
            if (rootItem == null || rootItem.TemplateId != DrawerTemplateId)
            {
                return false;
            }

            foreach (var renderer in renderers)
            {
                if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                {
                    return true;
                }

                if (renderer != null && renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
