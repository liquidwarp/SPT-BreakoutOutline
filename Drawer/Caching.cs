using UnityEngine;
using System.Collections;

namespace BreakoutOutlines.Drawer
{
    public partial class LootOutlineController
    {
        // Async cache builder
        private IEnumerator CacheBuilderLoop()
        {
            // Idles when the queue is empty; otherwise processes up to CacheBudgetSeconds of work per frame.
            while (true)
            {
                if (_cacheQueue.Count == 0)
                {
                    yield return null;
                    continue;
                }

                float start = Time.realtimeSinceStartup;
                int processed = 0;
                int built = 0;
                int failed = 0;
                while (_cacheQueue.Count > 0 && (Time.realtimeSinceStartup - start) < CacheBudgetSeconds)
                {
                    var req = _cacheQueue.Dequeue();
                    _pendingCacheIds.Remove(req.InstanceId);
                    processed++;

                    if (req.Go == null) continue;
                    if (_rendererCache.ContainsKey(req.InstanceId))
                        continue;

                    float buildStart = Time.realtimeSinceStartup;
                    var rd = CollectRenderers(req.Go, req.ExpandToPrefabRoot, req.IsBody);
                    float buildMs = (Time.realtimeSinceStartup - buildStart) * 1000f;
                    if (Plugin.DebugLogging.Value)
                    {
                        Plugin.LogSource?.LogInfo($"[BreakoutOutline][PERF][CACHE ITEM] name='{req.Go.name}' " + $"ms={buildMs:F3} entries={rd.Entries.Length} "
                                                                                                               + $"body={req.IsBody} expanded={req.ExpandToPrefabRoot}");
                    }

                    if (rd.Entries.Length > 0)
                    {
                        _rendererCache[req.InstanceId] = rd;
                        _failRetryAt.Remove(req.InstanceId);
                        _cacheBuiltSincePass = true;
                        built++;
                    }
                    else
                    {
                        failed++;
                        _failRetryAt[req.InstanceId] = Time.realtimeSinceStartup + (req.IsBody ? BodyFailRetrySeconds : ItemFailRetrySeconds);
                        if (Plugin.DebugLogging.Value && !req.IsBody && !req.ExpandToPrefabRoot && _loggedItemFailures.Add(req.Go.name))
                        {
                            int totalChildren = req.Go.GetComponentsInChildren<Transform>(true).Length;
                            int activeRends = req.Go.GetComponentsInChildren<Renderer>(false).Length;
                            int allRends = req.Go.GetComponentsInChildren<Renderer>(true).Length;
                            Plugin.LogSource?.LogInfo($"[BreakoutOutline] Item '{req.Go.name}' produced 0 entries " + $"(children={totalChildren}, activeRenderers={activeRends}, "
                                                                                                                    + $"allRenderers={allRends}, activeInHierarchy={req.Go.activeInHierarchy})");
                        }
                    }
                }

                if (Plugin.DebugLogging.Value)
                {
                    Plugin.LogSource?.LogInfo($"[BreakoutOutline][PERF][CACHE] ms={(Time.realtimeSinceStartup - start) * 1000f:F3} "
                                              + $"processed={processed} built={built} failed={failed} " + $"remaining={_cacheQueue.Count} cached={_rendererCache.Count}");
                }

                yield return null;
            }
        }
    }
}
