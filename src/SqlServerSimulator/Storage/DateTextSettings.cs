namespace SqlServerSimulator.Storage;

/// <summary>
/// What a date string reads as besides its text: the session's <c>SET
/// DATEFORMAT</c> order, the language its month names are in and the
/// <c>two digit year cutoff</c> of its request. A plan, or a value converted
/// from text and kept, is good only for the settings it was made under.
/// </summary>
internal sealed class DateTextSettings(DateOrder order, Language language, TwoDigitYearCutoff cutoff) : IEquatable<DateTextSettings>
{
    /// <summary>us_english's, under the stock cutoff.</summary>
    public static readonly DateTextSettings Default = new(DateOrder.Mdy, Language.Default, TwoDigitYearCutoff.Default);

    public readonly DateOrder Order = order;
    public readonly Language Language = language;
    public readonly TwoDigitYearCutoff Cutoff = cutoff;

    private static readonly AsyncLocal<DateTextSettings?> current = new();

    /// <summary>
    /// The settings of the session whose statement is running, which
    /// <see cref="SimulatedDbConnection.PublishDateTextSettings"/> puts here
    /// because the string → date-time conversion they steer runs inside
    /// <see cref="SqlValue.CoerceTo"/>, which has no session to ask. An
    /// <see cref="AsyncLocal{T}"/> rather than a thread-static so it flows into
    /// the parallel grouped accumulation's tasks. Unset, they are
    /// <see cref="Default"/>.
    /// </summary>
    public static DateTextSettings Current
    {
        get => current.Value ?? Default;
        set => current.Value = value;
    }

    /// <summary>
    /// Puts the settings current now back once disposed, around a statement of
    /// another session run inside this one's, a linked server's, which
    /// publishes its own: <c>using var settings = DateTextSettings.Keep();</c>.
    /// </summary>
    public static Kept Keep() => new(Current);

    /// <summary>What <see cref="Keep"/> puts back.</summary>
    public readonly ref struct Kept(DateTextSettings settings)
    {
        private readonly DateTextSettings settings = settings;

        public void Dispose() => Current = this.settings;
    }

    /// <summary>Whether these are the three given, each of which has one instance per value.</summary>
    public bool Are(DateOrder order, Language language, TwoDigitYearCutoff cutoff) =>
        ReferenceEquals(this.Order, order) && ReferenceEquals(this.Language, language) && ReferenceEquals(this.Cutoff, cutoff);

    public bool Equals(DateTextSettings? other) =>
        ReferenceEquals(this, other) || (other is not null && this.Are(other.Order, other.Language, other.Cutoff));

    public override bool Equals(object? obj) => this.Equals(obj as DateTextSettings);

    public override int GetHashCode() => HashCode.Combine(this.Order, this.Language, this.Cutoff);
}
