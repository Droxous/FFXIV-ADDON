// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Data;

// The best move on a Mini Cactpot ticket: nine fields hold the numbers 1 to 9, four get opened, then one line pays by its sum.
internal sealed class CactpotBoard
{
    internal const int Opened = 4;
    // MGP for the sums 6 to 24.
    private static readonly int[] Payouts = [10000, 36, 720, 360, 80, 252, 108, 72, 54, 180, 72, 180, 119, 36, 306, 1080, 144, 1800, 3600];

    // In the order of the window's line buttons.
    internal static readonly int[][] Lines = [[0, 4, 8], [0, 3, 6], [1, 4, 7], [2, 5, 8], [2, 4, 6], [0, 1, 2], [3, 4, 5], [6, 7, 8]];

    private readonly Dictionary<int, double> _known = [];

    // The field to open next. Zeros are fields that are still closed.
    public int BestField(IReadOnlyList<int> numbers)
    {
        int[] board = [.. numbers];
        return Enumerable.Range(0, board.Length).Where(x => board[x] == 0).MaxBy(x => ValueOfOpening(board, x));
    }

    public int BestLine(IReadOnlyList<int> numbers)
    {
        List<int> left = [.. Enumerable.Range(1, 9).Except(numbers)];
        return Enumerable.Range(0, Lines.Length).MaxBy(x => ValueOfLine(numbers, Lines[x], left));
    }

    internal double ValueOf(int[] board)
    {
        int key = board.Aggregate(0, (x, y) => (x * 10) + y);
        if (_known.TryGetValue(key, out double value))
            return value;

        if (board.Count(x => x != 0) >= Opened)
        {
            List<int> left = [.. Enumerable.Range(1, 9).Except(board)];
            value = Lines.Max(x => ValueOfLine(board, x, left));
        }
        else
            value = Enumerable.Range(0, board.Length).Where(x => board[x] == 0).Max(x => ValueOfOpening(board, x));
        return _known[key] = value;
    }

    private double ValueOfOpening(int[] board, int field)
    {
        double sum = 0;
        int count = 0;
        for (int number = 1; number <= 9; number++)
        {
            if (board.Contains(number))
                continue;

            board[field] = number;
            sum += ValueOf(board);
            board[field] = 0;
            count++;
        }

        return sum / count;
    }

    // The average over all numbers that can still be under the closed fields.
    private static double ValueOfLine(IReadOnlyList<int> board, int[] line, List<int> left)
    {
        int closed = line.Count(x => board[x] == 0);
        double sum = 0;
        int count = 0;
        Add(0, closed, line.Sum(x => board[x]));
        return sum / count;

        void Add(int from, int open, int total)
        {
            if (open == 0)
            {
                sum += Payouts[total - 6];
                count++;
                return;
            }

            for (int i = from; i < left.Count; i++)
                Add(i + 1, open - 1, total + left[i]);
        }
    }
}
