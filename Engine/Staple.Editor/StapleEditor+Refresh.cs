using Newtonsoft.Json;
using Staple.Internal;
using Staple.Jobs;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace Staple.Editor;

internal partial class StapleEditor
{
    private static Regex stagingProgressRegex = StagingProgressRegex();

    [GeneratedRegex("\\[(.*?)\\/(.*?)\\]((.|\\n)*)")]
    private static partial Regex StagingProgressRegex();

    private static readonly List<string> excludedStagingRefreshExtensions =
    [
        AssetSerialization.SceneExtension,
    ];

    /// <summary>
    /// Pushes an asset refresh phase. Used to make <see cref="RefreshingAssets"/> easier to manage.
    /// </summary>
    private void PushAssetRefresh()
    {
        lock(backgroundLock)
        {
            refreshAssetsCounter++;
        }
    }

    /// <summary>
    /// Pops an asset refresh phase. Used to make <see cref="RefreshingAssets"/> easier to manage.
    /// </summary>
    private void PopAssetRefresh()
    {
        lock (backgroundLock)
        {
            refreshAssetsCounter--;

            if(refreshAssetsCounter <= 0)
            {
                refreshAssetsCounter = 0;

                var finish = onFinishedRefreshingAssets;

                onFinishedRefreshingAssets = null;

                finish?.Invoke();
            }
        }
    }

    private void RecordScene()
    {
        var scenePath = Path.Combine(BasePath, "Cache", $"LastScene.{AssetSerialization.SceneExtension}");

        try
        {
            File.Delete(scenePath);
        }
        catch (Exception)
        {
        }

        if (Scene.Current != null)
        {
            try
            {
                var scene = Scene.Current.Serialize();

                var json = JsonConvert.SerializeObject(scene.container, Formatting.Indented, Staple.Tooling.Utilities.JsonSettings);

                File.WriteAllText(scenePath, json);
            }
            catch (Exception)
            {
            }
        }
    }

    private bool LoadRecordedScene()
    {
        var scenePath = Path.Combine(BasePath, "Cache", $"LastScene.{AssetSerialization.SceneExtension}");

        var scene = ResourceManager.instance.LoadRawSceneFromPath(scenePath);

        if (scene != null)
        {
            Physics3D.Instance.DestroyAllBodies();

            Scene.SetActiveScene(scene);

            return true;
        }

        return false;
    }

    /// <summary>
    /// Refreshes the current assets and optionally updates the C# project
    /// </summary>
    /// <param name="onFinish">Callback when finished</param>
    /// <param name="updateProject">Whether to update the project</param>
    public void RefreshAssets(bool updateProject, Action onFinish)
    {
        void Finish()
        {
            QueryChangedAssets(currentPlatform, (assets) =>
            {
                RefreshStaging(currentPlatform, () =>
                {
                    RefreshChangedAssets(assets);

                    onFinish?.Invoke();
                },
                updateProject ? StagingRefreshFlags.UpdateProject | StagingRefreshFlags.CheckBuild : StagingRefreshFlags.CheckBuild);
            });
        }

        if (RefreshingAssets)
        {
            onFinishedRefreshingAssets += Finish;

            return;
        }

        Finish();
    }

    /// <summary>
    /// Gets a list of all changed assets
    /// </summary>
    /// <param name="platform">The platform to check</param>
    /// <param name="onFinish">A callback with a list of changed assets</param>
    public void QueryChangedAssets(AppPlatform platform, Action<string[]> onFinish)
    {
        if(RefreshingAssets)
        {
            onFinishedRefreshingAssets += () => QueryChangedAssets(platform, onFinish);

            return;
        }

        PushAssetRefresh();

        projectBrowser.UpdateProjectBrowserNodes();

        projectBrowser.CreateMissingMetaFiles(() =>
        {
            var bakerPath = Path.Combine(Storage.StapleBasePath, "Tools", "bin", "Baker");

            if (projectAppSettings == null)
            {
                PopAssetRefresh();

                return;
            }

            var handle = JobScheduler.Schedule(new ActionJob(() =>
            {
                try
                {
                    if (projectAppSettings.platforms.TryGetValue(platform, out var platformData))
                    {
                        var rendererParameters = new HashSet<string>();

                        foreach (var item in platformData.renderers)
                        {
                            switch (item)
                            {
                                case RendererType.Direct3D12:

                                    rendererParameters.Add("-r d3d12");

                                    break;

                                case RendererType.Metal:

                                    rendererParameters.Add("-r metal");

                                    break;

                                case RendererType.Vulkan:

                                    rendererParameters.Add("-r spirv");

                                    break;
                            }
                        }

                        string[] packageDirectories = [];

                        try
                        {
                            packageDirectories = Directory.GetDirectories(Path.Combine(BasePath, "Cache", "Packages"));
                        }
                        catch (Exception)
                        {
                        }

                        var packageArgs = "";

                        foreach (var directory in packageDirectories)
                        {
                            packageArgs += $"-i \"{directory}\" ";
                        }

                        var args = $"-i \"{BasePath}/Assets\" {packageArgs} -o \"{BasePath}/Cache/Staging/{platform}\" " +
                            $"-platform {platform} -editor {string.Join(" ", rendererParameters)} -report-changed".Replace("\\", "/");

                        var processInfo = new ProcessStartInfo(bakerPath, args)
                        {
                            CreateNoWindow = true,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            WindowStyle = ProcessWindowStyle.Hidden,
                            WorkingDirectory = Environment.CurrentDirectory
                        };

                        var process = new Process
                        {
                            StartInfo = processInfo
                        };

                        var changes = new List<string>();

                        Staple.Tooling.Utilities.ExecuteAndCollectProcess(process,
                            (m) =>
                            {
                                changes.Add(m);
                            });

                        PopAssetRefresh();

                        ThreadHelper.Dispatch(() =>
                        {
                            onFinish?.Invoke(changes.ToArray());
                        });
                    }
                }
                catch (Exception)
                {
                    PopAssetRefresh();

                    ThreadHelper.Dispatch(() =>
                    {
                        onFinish?.Invoke([]);
                    });
                }
            },
            (e) =>
            {
                Log.Error(e);

                onFinish?.Invoke([]);
            }));

            StartBackgroundTask(handle);
        });
    }

    /// <summary>
    /// Attempts to refresh/reload any loaded assets that were just changed
    /// </summary>
    /// <param name="changedAssets">A list of changed assets</param>
    public void RefreshChangedAssets(Span<string> changedAssets)
    {
        foreach (var item in changedAssets)
        {
            if (item.Length <= BasePath.Length)
            {
                continue;
            }

            var assetPath = item.Replace('\\', '/').Substring(BasePath.Length + 1);

            var guid = AssetDatabase.GetAssetGuid(assetPath);

            if (guid == null)
            {
                continue;
            }

            var type = AssetDatabase.GetAssetType(guid);

            switch (type)
            {
                case string s when s == typeof(Material).FullName:

                    ResourceManager.instance.ReloadMaterial(guid);

                    break;

                case string s when s == typeof(Shader).FullName:

                    ResourceManager.instance.ReloadShader(guid);

                    break;

                case string s when s == typeof(ComputeShader).FullName:

                    ResourceManager.instance.ReloadComputeShader(guid);

                    break;

                case string s when s == typeof(Mesh).FullName:

                    ResourceManager.instance.ReloadMeshAsset(guid);

                    break;

                case string s when s == typeof(TextAsset).FullName:

                    ResourceManager.instance.ReloadTextAsset(guid);

                    break;

                case string s when s == typeof(AudioClip).FullName:

                    ResourceManager.instance.ReloadAudioClip(guid);

                    break;

                case string s when s == typeof(FontAsset).FullName:

                    ResourceManager.instance.ReloadFont(guid);

                    break;

                case string s when s == typeof(Texture).FullName:

                    ResourceManager.instance.ReloadTexture(guid);

                    break;
            }
        }

        if(changedAssets.Length > 0)
        {
            foreach (var method in registeredAssetReloadMethods)
            {
                try
                {
                    method.Invoke(null, []);
                }
                catch (Exception e)
                {
                    Log.Error($"Failed to execute {typeof(OnAssetsReimportedAttribute).Name} method " +
                        $"{method.DeclaringType.FullName}.{method.Name}: {e}");
                }
            }
        }
    }

    /// <summary>
    /// Refreshes the assets cache and optionally updates the C# project
    /// </summary>
    /// <param name="platform">The current platform</param>
    /// <param name="onFinish">Callback when finished</param>
    /// <param name="flags">Flags for how the refresh should behave</param>
    public void RefreshStaging(AppPlatform platform, Action onFinish, StagingRefreshFlags flags)
    {
        if (editorMode == EditorMode.Normal)
        {
            if (gameLoadDisabled || RefreshingAssets)
            {
                return;
            }

            if(flags.HasFlag(StagingRefreshFlags.ReloadScene))
            {
                RecordScene();
            }

            PushAssetRefresh();

            lock (backgroundLock)
            {
                needsRefreshStaging = false;
            }
        }

        projectBrowser.UpdateProjectBrowserNodes();

        projectBrowser.CreateMissingMetaFiles(() =>
        {
            var bakerPath = Path.Combine(Storage.StapleBasePath, "Tools", "bin", "Baker");

            void Finish()
            {
                if (projectAppSettings == null)
                {
                    PopAssetRefresh();

                    return;
                }

                var progress = 0.0f;
                var message = "";

                var handle = JobScheduler.Schedule(new ActionJob(() =>
                {
                    try
                    {
                        if (projectAppSettings.platforms.TryGetValue(platform, out var platformData))
                        {
                            var rendererParameters = new HashSet<string>();

                            foreach (var item in platformData.renderers)
                            {
                                switch (item)
                                {
                                    case RendererType.Direct3D12:

                                        rendererParameters.Add("-r d3d12");

                                        break;

                                    case RendererType.Metal:

                                        rendererParameters.Add("-r metal");

                                        break;

                                    case RendererType.Vulkan:

                                        rendererParameters.Add("-r spirv");

                                        break;
                                }
                            }

                            string[] packageDirectories = [];

                            try
                            {
                                packageDirectories = Directory.GetDirectories(Path.Combine(BasePath, "Cache", "Packages"));
                            }
                            catch (Exception)
                            {
                            }

                            var packageArgs = "";

                            foreach (var directory in packageDirectories)
                            {
                                packageArgs += $"-i \"{directory}\" ";
                            }

                            var args = $"-i \"{BasePath}/Assets\" {packageArgs} -o \"{BasePath}/Cache/Staging/{platform}\" -platform {platform} -editor {string.Join(" ", rendererParameters)}".Replace("\\", "/");

                            var processInfo = new ProcessStartInfo(bakerPath, args)
                            {
                                CreateNoWindow = true,
                                RedirectStandardOutput = true,
                                RedirectStandardError = true,
                                WindowStyle = ProcessWindowStyle.Hidden,
                                WorkingDirectory = Environment.CurrentDirectory
                            };

                            var process = new Process
                            {
                                StartInfo = processInfo
                            };

                            Staple.Tooling.Utilities.ExecuteAndCollectProcess(process,
                                (m) =>
                                {
                                    var match = stagingProgressRegex.Match(m);

                                    if (match.Success &&
                                        int.TryParse(match.Groups[1].Value, out var left) &&
                                        int.TryParse(match.Groups[2].Value, out var right))
                                    {
                                        progress = left / (float)right;

                                        message = match.Groups[3].Value;

                                        instance.SetBackgroundProgress(progress, message);
                                    }
                                });

                            PopAssetRefresh();
                        }
                    }
                    catch (Exception)
                    {
                        PopAssetRefresh();
                    }

                    if (editorMode == EditorMode.Normal)
                    {
                        ThreadHelper.Dispatch(() =>
                        {
                            try
                            {
                                if (flags.HasFlag(StagingRefreshFlags.UpdateProject))
                                {
                                    UnloadGame();
                                    LoadGame();
                                }

                                if (flags.HasFlag(StagingRefreshFlags.ReloadScene))
                                {
                                    World.Current?.Iterate((entity) =>
                                    {
                                        World.Current.IterateComponents(entity,
                                            (component) =>
                                            {
                                                if (component is IComponentDisposable disposable)
                                                {
                                                    disposable.DisposeComponent();
                                                }
                                            });
                                    });

                                    ResourceManager.instance.Clear();
                                }

                                ShowBackgroundProcess();

                                AssetDatabase.Reload(Path.Combine(BasePath, "Cache", "AssetDatabase"),
                                    () =>
                                    {
                                        ThreadHelper.Dispatch(() =>
                                        {
                                            projectBrowser.UpdateProjectBrowserNodes();

                                            var loaded = false;

                                            if (flags.HasFlag(StagingRefreshFlags.ReloadScene))
                                            {
                                                loaded = LoadRecordedScene();
                                            }

                                            if(!loaded && flags.HasFlag(StagingRefreshFlags.LoadLastScene))
                                            {
                                                if ((lastOpenScene?.Length ?? 0) > 0)
                                                {
                                                    Scene scene = null;

                                                    if (sceneMode == SceneMode.Prefab)
                                                    {
                                                        World.Current = new();
                                                        scene = new();

                                                        var prefab = ResourceManager.instance.LoadRawPrefabFromPath(lastOpenScene);

                                                        if (prefab != null)
                                                        {
                                                            SceneSerialization.InstantiatePrefab(default, prefab.data);
                                                        }
                                                    }
                                                    else
                                                    {
                                                        scene = ResourceManager.instance.LoadRawSceneFromPath(lastOpenScene);
                                                    }

                                                    Scene.SetActiveScene(scene);
                                                }
                                                else
                                                {
                                                    Scene.SetActiveScene(null);
                                                }
                                            }

                                            ResetScenePhysics(false);

                                            HideBackgroundProcess();

                                            onFinish?.Invoke();
                                        });
                                    });
                            }
                            catch (Exception e)
                            {
                                Log.Error(e.ToString());

                                HideBackgroundProcess();
                            }
                        });
                    }
                    else
                    {
                        HideBackgroundProcess();

                        onFinish?.Invoke();
                    }
                }));

                StartBackgroundTask(handle);
            }

            if (flags.HasFlag(StagingRefreshFlags.UpdateProject))
            {
                AssetDatabase.Reload(Path.Combine(BasePath, "Cache", "AssetDatabase"),
                    () =>
                    {
                        UpdateCSProj(platform, flags.HasFlag(StagingRefreshFlags.CheckBuild), true, Finish);
                    });
            }
            else
            {
                Finish();
            }
        });
    }
}
