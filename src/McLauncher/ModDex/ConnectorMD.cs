using System.Text.Json;

namespace McLauncher.ModDex;

public static class ConnectorMd
{
    private static HttpClient Client = null;
    
    private static readonly string BaseUrl = "https://moddex.gg/api/v2/";
    private static readonly string ModPacks = BaseUrl + "projects?type=modpack&per_page=50&page=1";
    
    public static void Connector()
    {
        Client = new HttpClient();

        Client.DefaultRequestHeaders.Add(
            "X-Client", "MyModManager/1.0"
        );
    }

    public async static Task<List<ModPack>> GetAllPacks()
    {
        var json = await Client.GetStringAsync(ModPacks);
        var result = JsonSerializer.Deserialize<ApiResponse<ModPack>>(json);
        
        return result.Data;
    }
}