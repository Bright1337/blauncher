using System.Text.Json;

namespace McLauncher.ModDex;

public enum ModPackSortOrder
{
    HighestRanking,
    Newest,
    MostDownloaded,
    RecentlyUpdated,
    HighestRated,
    MostRated
}

public sealed class ConnectorMd(HttpClient client)
{
    private const string BaseUrl = "https://moddex.gg/api/v2/projects";
    private const int PageSize = 32;

    public async Task<ModPackPage> GetPacksPageAsync(int page, ModPackSortOrder sortOrder = ModPackSortOrder.HighestRanking,
        CancellationToken cancellationToken = default, string? searchQuery = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        var sort = sortOrder switch
        {
            ModPackSortOrder.HighestRanking => "bayesian_rating",
            ModPackSortOrder.Newest => "published_at",
            ModPackSortOrder.MostDownloaded => "downloads_count",
            ModPackSortOrder.RecentlyUpdated => "last_updated_at",
            ModPackSortOrder.HighestRated => "average_rating",
            ModPackSortOrder.MostRated => "total_ratings",
            _ => throw new ArgumentOutOfRangeException(nameof(sortOrder), sortOrder, "Unsupported modpack sort order.")
        };

        var search = string.IsNullOrWhiteSpace(searchQuery) ? string.Empty : $"&q={Uri.EscapeDataString(searchQuery.Trim())}";
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{BaseUrl}?type=modpack&per_page={PageSize}&page={page}&sort={sort}{search}");
        request.Headers.Add("X-Client", "MyModManager/1.0");

        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var result = JsonSerializer.Deserialize<ApiResponse<ModPack>>(json)
            ?? throw new JsonException("The ModDex response was empty.");

        return new ModPackPage(result.Data ?? [], !string.IsNullOrWhiteSpace(result.Links?.Next));
    }
}

public sealed class ModPackPaginator(ConnectorMd connector, ModPackSortOrder sortOrder = ModPackSortOrder.HighestRanking,
    string? searchQuery = null)
{
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private readonly List<ModPack> _modPacks = [];
    private int _nextPage = 1;

    public IReadOnlyList<ModPack> ModPacks => _modPacks;
    public int NextPage => _nextPage;
    public bool HasMore { get; private set; } = true;
    public bool IsLoading { get; private set; }
    public bool HasError { get; private set; }

    public async Task<bool> LoadNextPageAsync(CancellationToken cancellationToken = default)
    {
        if (!await _loadLock.WaitAsync(0, cancellationToken)) return false;

        try
        {
            if (!HasMore) return false;

            IsLoading = true;
            HasError = false;
            try
            {
                var page = await connector.GetPacksPageAsync(_nextPage, sortOrder, cancellationToken, searchQuery);
                _modPacks.AddRange(page.ModPacks);
                HasMore = page.HasNext;
                _nextPage++;
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                HasError = true;
                throw;
            }
            finally
            {
                IsLoading = false;
            }
        }
        finally
        {
            _loadLock.Release();
        }
    }
}