using System.Collections;
using System.Data.Common;
using System.Globalization;

namespace SqlServerSimulator;

/// <summary>
/// <see cref="DbParameterCollection"/> for the simulator's command pipeline.
/// Adds strongly-typed indexers and an <see cref="Add(SimulatedDbParameter)"/>
/// overload so callers that have downcast a <c>DbCommand</c> to
/// <see cref="SimulatedDbCommand"/> can work with
/// <see cref="SimulatedDbParameter"/> directly — mirrors the same
/// <c>SqlParameterCollection</c> shape <c>Microsoft.Data.SqlClient</c>
/// exposes. As there, a parameter is in one collection at a time, and one
/// without a name is given one: <c>Parameter1</c>, <c>Parameter2</c>…
/// </summary>
public sealed class SimulatedDbParameterCollection : DbParameterCollection, IReadOnlyList<SimulatedDbParameter>
{
    private readonly List<SimulatedDbParameter> parameters = [];

    /// <summary>The parameters, for the engine to loop over without the enumerator object the collection's own shape costs.</summary>
    internal ReadOnlySpan<SimulatedDbParameter> AsSpan() => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(this.parameters);

    /// <inheritdoc/>
    public override int Count => this.parameters.Count;

    /// <inheritdoc/>
    public override object SyncRoot => ((ICollection)this.parameters).SyncRoot;

    /// <summary>Strongly-typed indexer; shadows <see cref="DbParameterCollection.this[int]"/>.</summary>
    public new SimulatedDbParameter this[int index]
    {
        get => this.parameters[this.Within(index)];
        set => this.Replace(this.Within(index), value);
    }

    /// <summary>Strongly-typed indexer; shadows <see cref="DbParameterCollection.this[string]"/>.</summary>
    public new SimulatedDbParameter this[string parameterName]
    {
        get => this.parameters[this.Named(parameterName)];
        set => this.Replace(this.Named(parameterName), value);
    }

    private int Within(int index) => index >= 0 && index < this.parameters.Count ? index
#pragma warning disable CA2201 // SqlParameterCollection's own exception.
        : throw new IndexOutOfRangeException(string.Create(CultureInfo.InvariantCulture, $"Invalid index {index} for this SqlParameterCollection with Count={this.parameters.Count}."));

    private int Named(string parameterName) => this.IndexOf(parameterName) is var index and >= 0 ? index
        : throw new IndexOutOfRangeException($"A SqlParameter with ParameterName '{parameterName}' is not contained by this SqlParameterCollection.");
#pragma warning restore CA2201

    // The value as one this collection may hold at index, -1 for one it has yet
    // to: no other's, nor in it twice.
    private SimulatedDbParameter Admit(object? value, int index = -1)
    {
        var parameter = Typed(value);
        if (parameter.Owner is { } owner && (!ReferenceEquals(owner, this) || this.parameters.IndexOf(parameter) != index))
            throw new ArgumentException("The SqlParameter is already contained by another SqlParameterCollection.");
        parameter.Owner = this;
        // One the TDS endpoint made without a name binds by its place.
        if (parameter.ParameterName.Length == 0 && !parameter.FromWire)
        {
            var number = 1;
            while (this.IndexOf($"Parameter{number}") >= 0)
                number++;
            parameter.ParameterName = $"Parameter{number}";
        }
        return parameter;
    }

    private static SimulatedDbParameter Typed(object? value) => value switch
    {
        SimulatedDbParameter given => given,
        null => throw new ArgumentNullException(nameof(value), "The SqlParameterCollection only accepts non-null SqlParameter type objects."),
        _ => throw new InvalidCastException($"The SqlParameterCollection only accepts non-null {typeof(SimulatedDbParameter)} type objects, not {value.GetType()} objects."),
    };

    private void Replace(int index, object? value)
    {
        var parameter = this.Admit(value, index);
        if (ReferenceEquals(this.parameters[index], parameter))
            return;
        this.parameters[index].Owner = null;
        this.parameters[index] = parameter;
    }

    /// <inheritdoc/>
    public override int Add(object value)
    {
        this.parameters.Add(this.Admit(value));
        return this.parameters.Count - 1;
    }

    /// <summary>
    /// Adds <paramref name="value"/> to the collection and returns it, mirroring
    /// <c>SqlParameterCollection.Add(SqlParameter)</c>'s chainable shape.
    /// </summary>
    public SimulatedDbParameter Add(SimulatedDbParameter value)
    {
        this.parameters.Add(this.Admit(value));
        return value;
    }

    /// <inheritdoc/>
    public override void AddRange(Array values)
    {
        ArgumentNullException.ThrowIfNull(values);
        // Nothing is added beside a value of another type.
        foreach (var value in values)
            _ = Typed(value);
        foreach (var value in values)
            this.parameters.Add(this.Admit(value));
    }

    /// <summary>Strongly-typed <see cref="IEnumerable{T}.GetEnumerator"/> via <see cref="IReadOnlyList{T}"/>.</summary>
    IEnumerator<SimulatedDbParameter> IEnumerable<SimulatedDbParameter>.GetEnumerator() => this.parameters.GetEnumerator();

    /// <inheritdoc/>
    public override void Clear()
    {
        foreach (var parameter in this.parameters)
            parameter.Owner = null;
        this.parameters.Clear();
    }

    /// <inheritdoc/>
    public override bool Contains(object value) => this.IndexOf(value) >= 0;

    /// <inheritdoc/>
    public override bool Contains(string value) => this.IndexOf(value) >= 0;

    /// <inheritdoc/>
    public override void CopyTo(Array array, int index) => ((ICollection)this.parameters).CopyTo(array, index);

    /// <inheritdoc/>
    public override IEnumerator GetEnumerator() => this.parameters.GetEnumerator();

    /// <inheritdoc/>
    public override int IndexOf(object value) => value is SimulatedDbParameter parameter ? this.parameters.IndexOf(parameter) : -1;

    /// <inheritdoc/>
    public override int IndexOf(string parameterName) =>
        this.parameters.FindIndex(p => string.Equals(p.ParameterName, parameterName, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc/>
    public override void Insert(int index, object value) => this.parameters.Insert(index, this.Admit(value));

    /// <inheritdoc/>
    public override void Remove(object value)
    {
        if (value is null)
            throw new ArgumentNullException(nameof(value), "The SqlParameterCollection only accepts non-null SqlParameter type objects.");
        if (this.IndexOf(value) is var index and >= 0)
            this.RemoveAt(index);
        else
            throw new ArgumentException("Attempted to remove an SqlParameter that is not contained by this SqlParameterCollection.");
    }

    /// <inheritdoc/>
    public override void RemoveAt(int index)
    {
        if (index < 0 || index >= this.parameters.Count)
            throw new ArgumentOutOfRangeException(nameof(index), string.Create(CultureInfo.InvariantCulture, $"Invalid index {index} for this SqlParameterCollection with Count={this.parameters.Count}."));
        this.parameters[index].Owner = null;
        this.parameters.RemoveAt(index);
    }

    /// <inheritdoc/>
    public override void RemoveAt(string parameterName) => this.RemoveAt(this.Named(parameterName));

    /// <inheritdoc/>
    protected override DbParameter GetParameter(int index) => this[index];

    /// <inheritdoc/>
    protected override DbParameter GetParameter(string parameterName) => this[parameterName];

    /// <inheritdoc/>
    protected override void SetParameter(int index, DbParameter value) => this.Replace(this.Within(index), value);

    /// <inheritdoc/>
    protected override void SetParameter(string parameterName, DbParameter value) => this.Replace(this.Named(parameterName), value);
}
