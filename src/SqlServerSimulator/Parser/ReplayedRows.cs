using System.Collections;

namespace SqlServerSimulator.Parser;

/// <summary>
/// The rows of a plan over constants alone (<see cref="Selection.IsConstantProduct"/>),
/// run as far as they are read and replayed from then on. The numbers table's
/// last cross join reads the few rows its <c>TOP</c> asks for, where collecting
/// its right side first would take four billion.
/// </summary>
/// <remarks>
/// Several enumerations may be open at once, each at its own place. Rows past
/// <see cref="Kept"/> aren't kept: a plan over constants gives the same ones
/// when it is run again.
/// </remarks>
internal sealed class ReplayedRows(Func<IEnumerable<byte[]>> run) : IEnumerable<byte[]>
{
    private const int Kept = 1 << 17;

    private readonly List<byte[]> kept = [];

    private IEnumerator<byte[]>? running;

    private bool complete;

    public IEnumerator<byte[]> GetEnumerator()
    {
        for (var i = 0; i < Kept; i++)
        {
            if (i == this.kept.Count && !this.ReadAnother())
                yield break;
            yield return this.kept[i];
        }
        foreach (var row in run().Skip(Kept))
            yield return row;
    }

    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();

    private bool ReadAnother()
    {
        if (this.complete)
            return false;
        this.running ??= run().GetEnumerator();
        if (this.running.MoveNext())
        {
            this.kept.Add(this.running.Current);
            return true;
        }
        this.complete = true;
        this.running.Dispose();
        this.running = null;
        return false;
    }
}
