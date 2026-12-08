using Foreman.Application.Domain.Recipes;

namespace Foreman.Advisor;

/// <summary>
/// The game data (products, buildings, recipes, farms, settlement, research), read from the running game through the
/// Foreman route <c>/api/v1/mod/foreman/recipes</c> on first use and kept in memory: it does not change while a game
/// runs. <see cref="ReloadAsync"/> reads it again (another game version or other mods). Nothing is written to disk.
/// </summary>
public sealed class DataStore
{
    public const string Route = "/api/v1/mod/foreman/recipes";
    public const string StateRoute = "/api/v1/mod/foreman/recipes/state";

    private readonly LiveClient _client = new LiveClient();
    private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);
    private GameData? _data;

    /// <summary>The data, read from the game the first time.</summary>
    /// <exception cref="LiveException">The game is not running, has no game loaded, or the mod is older.</exception>
    public async Task<GameData> GetAsync()
    {
        if (_data is { } data)
        {
            return data;
        }

        await _lock.WaitAsync();
        try
        {
            return _data ??= new GameData(await _client.GetAsync<RecipesResponse>(Route));
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>The data, or null with the reason it could not be read (for the tool to return).</summary>
    public async Task<(GameData? Data, string? Error)> TryGetAsync()
    {
        try
        {
            return (await GetAsync(), null);
        }
        catch (LiveException ex)
        {
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// The data for the save that is loaded now: its unlocks and its multipliers, read fresh on every call
    /// (<c>/recipes/state</c> is small). If the game data itself differs from the copy kept (another game version
    /// or other mods), it is read again first.
    /// </summary>
    /// <exception cref="LiveException">The game is not running, has no game loaded, or the mod is older.</exception>
    public async Task<GameData> GetForSaveAsync()
    {
        GameData data = await GetAsync();
        RecipesState state = await _client.GetAsync<RecipesState>(StateRoute);
        if (state.Version != data.Version)
        {
            data = await ReloadAsync();
            state = await _client.GetAsync<RecipesState>(StateRoute);
        }

        return data.WithState(state);
    }

    /// <summary><see cref="GetForSaveAsync"/>, or null with the reason it could not be read.</summary>
    public async Task<(GameData? Data, string? Error)> TryGetForSaveAsync()
    {
        try
        {
            return (await GetForSaveAsync(), null);
        }
        catch (LiveException ex)
        {
            return (null, ex.Message);
        }
    }

    /// <summary>Forgets the copy in memory and reads the data from the game again.</summary>
    public async Task<GameData> ReloadAsync()
    {
        _data = null;
        return await GetAsync();
    }
}
