using System.Text.Json;
using McLauncher.Instances;

namespace McLauncher;

public static class IoManager
{
    private static readonly string basePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BLauncher");
    private static readonly string instancesPath = Path.Combine(basePath, "Instances");
    public static string InstancesPath => instancesPath;

    public static void Init()
    {
        CreateFolders();
    }

    private static void CreateFolders()
    {
        foreach (string folder in new string[] { basePath, instancesPath })
        {
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
        }
    }

    public static List<InstanceData?> GetInstances()
    {
        return Directory.GetFiles(instancesPath, "*.json")
            .Select(file => File.ReadAllText(file))
            .Select(json => JsonSerializer.Deserialize<InstanceData>(json))
            .ToList();
    }
}