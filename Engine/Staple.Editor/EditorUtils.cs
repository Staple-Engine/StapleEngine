using System.Text;
using System;
using System.IO;
using System.Linq;
using Staple.Internal;

namespace Staple.Editor;

public static class EditorUtils
{
    private static readonly string[] byteSizes =
    [
        "B",
        "KB",
        "MB",
        "GB",
        "TB"
    ];

    internal static Lazy<string> EditorPath = new(() =>
    {
        var basePath = Path.Combine(Storage.StapleBasePath, "Staging");

        try
        {
            if (!Directory.Exists(basePath))
            {
                basePath = Path.Combine(Storage.StapleBasePath, "Editor");
            }
        }
        catch (Exception)
        {
        }

        return basePath;
    });

    /// <summary>
    /// Checks if a file exists at a specific path
    /// </summary>
    /// <param name="path">The file's path</param>
    /// <returns>Whether it exists</returns>
    public static bool FileExists(string path)
    {
        try
        {
            return File.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Attempts to copy a file
    /// </summary>
    /// <param name="source">The source file</param>
    /// <param name="destination">The destination file</param>
    /// <returns>Whether it did so successfully</returns>
    public static bool CopyFile(string source, string destination)
    {
        try
        {
            File.Copy(source, destination, true);
        }
        catch(Exception)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Attempts to write file contents for a file
    /// </summary>
    /// <param name="path">The path to write to</param>
    /// <param name="contents">The contents to write</param>
    /// <returns>Whether it did so successfully</returns>
    public static bool WriteFile(string path, string contents)
    {
        CreateDirectory(Path.GetDirectoryName(path));

        try
        {
            File.WriteAllText(path, contents);
        }
        catch(Exception)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Attempts to write file contents for a file
    /// </summary>
    /// <param name="path">The path to write to</param>
    /// <param name="contents">The contents to write</param>
    /// <returns>Whether it did so successfully</returns>
    public static bool WriteFile(string path, byte[] contents)
    {
        CreateDirectory(Path.GetDirectoryName(path));

        try
        {
            File.WriteAllBytes(path, contents);
        }
        catch (Exception)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Attempts to create a directory
    /// </summary>
    /// <param name="path">The directory's path</param>
    public static void CreateDirectory(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch(Exception)
        {
        }
    }

    /// <summary>
    /// Attempts to delete a directory
    /// </summary>
    /// <param name="path">The directory's path</param>
    public static void DeleteDirectory(string path)
    {
        try
        {
            Directory.Delete(path, true);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Checks if a directory exists at a specific path
    /// </summary>
    /// <param name="path">The directory's path</param>
    /// <returns>Whether it exists</returns>
    public static bool DirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Attempts to copy a directory and its contents to another location
    /// </summary>
    /// <param name="source">The source path</param>
    /// <param name="destination">The target path</param>
    /// <returns>Whether it did so successfully</returns>
    public static bool CopyDirectory(string source, string destination)
    {
        if(Path.GetFileName(source).StartsWith('.'))
        {
            //Silently ignore hidden folders
            return true;
        }

        try
        {
            if(!Directory.Exists(source))
            {
                //Silently succeed
                return true;
            }
        }
        catch(Exception)
        {
        }

        CreateDirectory(destination);

        try
        {
            var files = Directory.GetFiles(source, "*");

            foreach (var file in files)
            {
                try
                {
                    File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
                }
                catch (Exception)
                {
                    return false;
                }
            }

            var directories = Directory.GetDirectories(source);

            foreach (var directory in directories)
            {
                if(!CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory))))
                {
                    return false;
                }
            }
        }
        catch (Exception)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Calculates the expanded camel case name for a field name
    /// </summary>
    /// <param name="self">The field name</param>
    /// <returns>The expanded camel case name</returns>
    public static string ExpandCamelCaseName(this string self)
    {
        var outString = new StringBuilder();

        var hadUppercase = true;
        var hadLowercase = false;
        var lastLowercaseIndex = 0;

        for (var i = 0; i < self.Length; i++)
        {
            if (char.IsUpper(self[i]))
            {
                if (!hadUppercase && i > 0 && !char.IsDigit(self[i - 1]))
                {
                    outString.Append(self.AsSpan(lastLowercaseIndex, i - lastLowercaseIndex));

                    if (outString.Length > 0)
                    {
                        outString.Append(' ');
                    }

                    lastLowercaseIndex = i;
                }

                outString.Append(self[i]);

                hadUppercase = true;

                if(i == self.Length - 1)
                {
                    break;
                }
            }
            else if (char.IsDigit(self[i]))
            {
                if (i > 0 && !char.IsDigit(self[i - 1]) && !char.IsWhiteSpace(self[i - 1]) && hadLowercase)
                {
                    outString.Append(self.AsSpan(lastLowercaseIndex, i - lastLowercaseIndex));

                    if (outString.Length > 0)
                    {
                        outString.Append(' ');
                    }
                }

                outString.Append(self[i]);

                hadUppercase = false;
                lastLowercaseIndex = (i + 1 < self.Length ? i + 1 : i);
            }
            else
            {
                if (hadUppercase)
                {
                    hadUppercase = false;
                    lastLowercaseIndex = i;
                }

                hadLowercase = true;
            }

            if (i == self.Length - 1)
            {
                if(hadLowercase)
                {
                    if (hadUppercase)
                    {
                        outString.Append(self.AsSpan(lastLowercaseIndex, (i + 1) - lastLowercaseIndex));
                    }
                    else
                    {
                        outString.Append(self.AsSpan(lastLowercaseIndex, (i + 1) - lastLowercaseIndex));
                    }
                }
            }
        }

        var result = outString.ToString();

        if(result.Length > 0 && char.IsLower(result[0]))
        {
            result = char.ToUpperInvariant(result[0]) + result.Substring(1);
        }

        return result;
    }

    /// <summary>
    /// Calculates a string with the abbreviated byte size of a byte count (For example: 1KB)
    /// </summary>
    /// <param name="size"></param>
    /// <returns></returns>
    public static string ByteSizeString(long size)
    {
        double longSize = size;
        var counter = 0;

        while (longSize >= 1024 && counter < byteSizes.Length)
        {
            counter++;

            longSize /= 1024;
        }

        return $"{longSize:0.00}{byteSizes[counter]}";
    }

    /// <summary>
    /// Refreshes the current assets
    /// </summary>
    /// <param name="onFinish">Callback when finished</param>
    public static void RefreshAssets(Action onFinish)
    {
        RefreshAssets(false, onFinish);
    }

    /// <summary>
    /// Refreshes the current assets
    /// </summary>
    /// <param name="updateProject">Whether to recompile the project</param>
    /// <param name="onFinish">Callback when finished</param>
    internal static void RefreshAssets(bool updateProject, Action onFinish)
    {
        var editor = StapleEditor.instance;

        editor.RefreshAssets(updateProject, () =>
        {
            ThumbnailCache.Clear();

            onFinish?.Invoke();
        });
    }

    public static void ShowMessageBox(string message, string buttonTitle, Action callback)
    {
        Platform.platformProvider.ShowMessageBox(MessageBoxType.Information, "Information", message, buttonTitle, null, callback);
    }

    public static void ShowMessageBox(string message, string yesTitle, string noTitle, Action onYes, Action onNo)
    {
        Platform.platformProvider.ShowMessageBox(MessageBoxType.Information, "Information", message, yesTitle, noTitle, onYes, onNo);
    }

    /// <summary>
    /// Attempts to save an <see cref="IStapleAsset"/>
    /// </summary>
    /// <param name="asset">The asset</param>
    public static void SaveAsset(IStapleAsset asset)
    {
        if(asset == null ||
            asset is not IGuidAsset guid ||
            guid.Guid?.Guid == null)
        {
            return;
        }

        var entry = AssetDatabase.GetAssetEntry(guid.Guid.Guid);

        if(entry == null)
        {
            return;
        }

        StapleEditor.SaveAsset(entry.path, asset);
    }

    /// <summary>
    /// Attempts to get the cache path of an asset
    /// </summary>
    /// <param name="basePath">The base path where the project is</param>
    /// <param name="path">The path we're handling</param>
    /// <param name="platform">The platform to check the cache for</param>
    /// <returns>The cache path, if any</returns>
    internal static string GetAssetCachePath(string basePath, string path, AppPlatform platform)
    {
        var cachePath = path.Replace("\\", "/");

        var index = Path.IsPathRooted(cachePath) ? cachePath.IndexOf("/Assets/") : -1;

        if (index >= 0)
        {
            cachePath = Path.Combine(basePath, "Cache", "Staging", platform.ToString(), cachePath.Substring(index + "/".Length)).Replace("\\", "/");
        }
        else
        {
            index = Path.IsPathRooted(cachePath) ? cachePath.IndexOf("/Packages/") : -1;

            if(index >= 0)
            {
                cachePath = Path.Combine(basePath, "Cache", "Staging", platform.ToString(), cachePath.Substring(index + "/Packages/".Length)).Replace("\\", "/");
            }
        }

        return cachePath;
    }

    /// <summary>
    /// Gets the root path to an asset
    /// </summary>
    /// <param name="assetPath">The path of the asset (not a GUID)</param>
    /// <returns>The root path, or null</returns>
    internal static string GetRootPath(string assetPath)
    {
        if(assetPath == null)
        {
            return null;
        }

        if(assetPath.StartsWith("Assets/"))
        {
            return Path.Combine(StapleEditor.instance.BasePath, assetPath);
        }

        return Path.Combine(StapleEditor.instance.BasePath, "Cache", "Packages", assetPath);
    }

    /// <summary>
    /// Attempts to get the local path of an existing asset full file path
    /// </summary>
    /// <param name="path">The path</param>
    /// <returns>The local path</returns>
    internal static string GetLocalPath(string path)
    {
        var cachePath = path.Replace("\\", "/");

        var index = Path.IsPathRooted(cachePath) ? cachePath.IndexOf("/Assets/") : -1;

        if (index >= 0)
        {
            cachePath = cachePath.Substring(index + 1);
        }

        return cachePath;
    }

    /// <summary>
    /// Gets the editor's scene camera and transform
    /// </summary>
    /// <param name="camera">The camera</param>
    /// <param name="cameraTransform">The camera's transform</param>
    /// <remarks>The camera and its transform won't have a valid entity</remarks>
    public static void GetSceneCamera(out Camera camera, out Transform cameraTransform)
    {
        var instance = StapleEditor.instance;

        camera = instance.camera;
        cameraTransform = instance.cameraTransform;
    }

    /// <summary>
    /// Executes a callback on <see cref="LifecycleComponent"/>
    /// </summary>
    /// <param name="callback">A callback to call for each valid <see cref="LifecycleComponent"/></param>
    /// <param name="eventType">The event type, for debugging</param>
    internal static void ExecuteEditorEvent(Action<LifecycleComponent> callback, string eventType)
    {
        World.Current?.IterateLifecycleComponents((contents) =>
        {
            for (var i = 0; i < contents.Length; i++)
            {
                ref var callable = ref contents[i];

                if (callable.ShouldExecuteEvents)
                {
                    try
                    {
                        callback(callable);
                    }
                    catch (Exception e)
                    {
                        Log.Debug($"{callable.Entity.Name} ({callable.GetType().FullName}): Exception thrown while handling {eventType}: {e}");
                    }
                }
            }
        },
        false);
    }

    /// <summary>
    /// Forces an entity to be selected, ignoring any selection changes
    /// </summary>
    /// <param name="selection">The selection</param>
    /// <param name="flags">A set of flags for how this force selection should be handled</param>
    public static void ForceSelection(Entity selection, EditorForceSelectionFlags flags)
    {
        if(!selection.IsValid)
        {
            return;
        }

        var editor = StapleEditor.instance;

        editor.SetSelectedEntity(selection);

        editor.forceSelectionFlags = flags;
    }

    /// <summary>
    /// Clears any forced selection
    /// </summary>
    public static void ClearForcedSelection()
    {
        var editor = StapleEditor.instance;

        editor.forceSelectionFlags = EditorForceSelectionFlags.None;
    }

    /// <summary>
    /// Attempts to get a preview of an asset, if any.
    /// </summary>
    /// <param name="guid">The asset guid</param>
    /// <returns>The preview, or null</returns>
    /// <remarks>This will not instantly return a valid value as the preview texture might be in the process of being generated</remarks>
    public static Texture GetAssetPreview(string guid)
    {
        var guidOrPath = AssetDatabase.GetAssetPath(guid) ?? guid;

        var result = ThumbnailCache.GetThumbnail(guidOrPath);

        if(result?.Disposed ?? true)
        {
            return null;
        }

        return result;
    }

    public static bool IsMouseClickingInScene(MouseButton button)
    {
        return StapleEditor.instance.IsMouseClickingInScene(button);
    }
}
