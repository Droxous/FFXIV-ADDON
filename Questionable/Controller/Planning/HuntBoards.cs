// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace Questionable.Controller.Planning;

// Finds the hunt board for a bill by its name, because no sheet links the two.
[RegisterSingleton]
internal sealed class HuntBoards(IDataManager dataManager, MappingTheRealmIpc mappingTheRealm, AetheryteFunctions aetheryteFunctions)
{
    internal sealed record Board(uint DataId, uint TerritoryId, Vector3 Position);

    // The first aetheryte of the city, to know whether the character has been there.
    private static readonly Dictionary<uint, (uint Territory, EAetheryteLocation Aetheryte)[]> Cities = new()
    {
        [1] = [(418, EAetheryteLocation.Ishgard)],
        [2] = [(628, EAetheryteLocation.Kugane), (635, EAetheryteLocation.RhalgrsReach)],
        [3] = [(819, EAetheryteLocation.Crystarium), (820, EAetheryteLocation.Eulmore)],
        [4] = [(962, EAetheryteLocation.OldSharlayan), (963, EAetheryteLocation.RadzAtHan)],
        [5] = [(1185, EAetheryteLocation.Tuliyollal), (1186, EAetheryteLocation.SolutionNine)],
    };

    private static readonly string[] Names = ["hunt board", "nuts board"];

    private static readonly TimeSpan LoadAgain = TimeSpan.FromMinutes(2);
    private Task<List<Board>>? _boards;
    private DateTime _loadedAt;

    // Null while they are still being looked up.
    public Board? Find(uint expansion, out bool loading)
    {
        // MappingTheRealm may not have been ready for it.
        if (_boards == null || _boards.IsCompleted && !(_boards.IsCompletedSuccessfully && _boards.Result.Count > 0) && DateTime.Now - _loadedAt > LoadAgain)
        {
            _loadedAt = DateTime.Now;
            _boards = Load();
        }

        loading = !_boards.IsCompleted;
        if (!_boards.IsCompletedSuccessfully)
            return null;

        foreach ((uint territory, EAetheryteLocation aetheryte) in CitiesFor(expansion))
            if (aetheryteFunctions.IsAetheryteUnlocked(aetheryte) && _boards.Result.FirstOrDefault(x => x.TerritoryId == territory) is { } board)
                return board;
        return null;
    }

    private static unsafe (uint Territory, EAetheryteLocation Aetheryte)[] CitiesFor(uint expansion) => expansion != 0
        ? Cities.GetValueOrDefault(expansion) ?? []
        // Only the own Grand Company's board.
        : PlayerState.Instance()->GrandCompany switch
        {
            1 => [(128, EAetheryteLocation.Limsa)],
            2 => [(132, EAetheryteLocation.Gridania)],
            3 => [(130, EAetheryteLocation.Uldah)],
            _ => [],
        };

    private async Task<List<Board>> Load()
    {
        List<uint> ids =
        [
            .. dataManager.GetExcelSheet<EObjName>(ClientLanguage.English)
                .Where(x => Names.Any(name => x.Singular.ExtractText().Contains(name, StringComparison.OrdinalIgnoreCase)))
                .Select(x => x.RowId),
        ];
        // All are asked for before the first wait, because what follows it can run on another thread.
        List<(uint Id, Task<(uint TerritoryId, Vector3 Position)[]> Found)> searches = [.. ids.Select(x => (x, mappingTheRealm.GetLocations(x)))];
        List<Board> boards = [];
        foreach ((uint id, Task<(uint TerritoryId, Vector3 Position)[]> found) in searches)
            foreach ((uint territory, Vector3 position) in await found.ConfigureAwait(false))
                boards.Add(new(id, territory, position));
        return boards;
    }
}
