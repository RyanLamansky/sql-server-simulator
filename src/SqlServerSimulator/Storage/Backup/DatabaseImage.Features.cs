using System.Text;
using SqlServerSimulator.Schemas;

namespace SqlServerSimulator.Storage.Backup;

// What features keep beside the objects DDL recreates and nothing but values:
// XML, spatial, JSON and vector indexes, full-text catalogs, stoplists and
// indexes, change tracking with its history, system versioning, edge
// constraints, bound defaults and rules, change data capture. Each travels as
// its values, ids and dates included, and is put back as an object of its
// own rather than replayed as a statement.
partial class DatabaseImage
{
    /// <summary>The database's own features, as <see cref="CaptureFeatures"/> writes them.</summary>
    private byte[] features = [];

    private static byte[] Written(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            write(writer);
        return stream.ToArray();
    }

    private static void WriteAll<T>(BinaryWriter w, IReadOnlyCollection<T> items, Action<T> write)
    {
        w.Write(items.Count);
        foreach (var item in items)
            write(item);
    }

    private static T[] ReadAll<T>(BinaryReader r, Func<T> read)
    {
        var items = new T[r.ReadInt32()];
        for (var i = 0; i < items.Length; i++)
            items[i] = read();
        return items;
    }

    private static void WriteNullable(BinaryWriter w, double? value)
    {
        w.Write(value is not null);
        if (value is { } number)
            w.Write(number);
    }

    private static double? ReadNullableDouble(BinaryReader r) => r.ReadBoolean() ? r.ReadDouble() : null;

    private void CaptureFeatures(Database database) => this.features = Written(w =>
    {
        WriteAll(w, [.. database.FullTextCatalogs.Select(static pair => pair.Value)], catalog =>
        {
            w.Write(catalog.Id);
            w.Write(catalog.Name);
            w.Write(catalog.IsDefault);
            w.Write(catalog.IsAccentSensitive);
            w.Write(catalog.PrincipalId);
            w.Write(catalog.CreateDate.Ticks);
        });
        WriteAll(w, [.. database.FullTextStoplists.Select(static pair => pair.Value)], list =>
        {
            w.Write(list.Id);
            w.Write(list.Name);
            w.Write(list.PrincipalId);
            w.Write(list.CreateDate.Ticks);
            w.Write(list.ModifyDate.Ticks);
            WriteAll(w, list.Words, word =>
            {
                w.Write(word.Lcid);
                w.Write(word.Stopword);
            });
        });
        w.Write(database.ChangeTracking is not null);
        if (database.ChangeTracking is { } tracking)
        {
            w.Write(tracking.RetentionPeriod);
            w.Write((int)tracking.RetentionUnit);
            w.Write(tracking.AutoCleanup);
        }
        WriteAll(w, [.. database.DdlTriggers.Select(static pair => pair.Value).Where(static trigger => trigger.FirstForEvents is not null || trigger.LastForEvents is not null)], trigger =>
        {
            w.Write(trigger.Name);
            BackupBinary.WriteInts(w, [.. trigger.FirstForEvents ?? []]);
            BackupBinary.WriteInts(w, [.. trigger.LastForEvents ?? []]);
        });
        WriteAll(w, [.. database.Schemas.SelectMany(static pair => pair.Value.AliasTypes.Select(static alias => alias.Value)).Where(static alias => alias.BoundDefault is not null || alias.BoundRule is not null)], alias =>
        {
            w.Write(alias.Schema.Name);
            w.Write(alias.Name);
            WriteBindings(w, alias.BoundDefault, alias.BoundRule);
        });
        w.Write(database.ChangeDataCapture is not null);
        database.ChangeDataCapture?.Write(w);
    });

    private static void WriteBindings(BinaryWriter w, DefaultObject? bound, RuleObject? rule)
    {
        foreach (var bindable in (ReadOnlySpan<BindableObject?>)[bound, rule])
        {
            w.Write(bindable is not null);
            if (bindable is null)
                continue;
            w.Write(bindable.Schema.Name);
            w.Write(bindable.Name);
        }
    }

    private static (DefaultObject? Default, RuleObject? Rule) ReadBindings(BinaryReader r, Database database) =>
        (r.ReadBoolean() ? database.Schemas[r.ReadString()].Defaults[r.ReadString()] : null, r.ReadBoolean() ? database.Schemas[r.ReadString()].Rules[r.ReadString()] : null);

    /// <summary>Puts the database's own features back in place of what <paramref name="database"/> holds.</summary>
    private void ApplyFeatures(Simulation simulation, Database database)
    {
        using var r = new BinaryReader(new MemoryStream(this.features), Encoding.UTF8);
        database.FullTextCatalogs.Clear();
        foreach (var catalog in ReadAll(r, () => new FullTextCatalog(r.ReadInt32(), r.ReadString(), r.ReadBoolean(), r.ReadBoolean(), r.ReadInt32(), ReadDate(r))))
            database.FullTextCatalogs[catalog.Name] = catalog;
        database.FullTextStoplists.Clear();
        foreach (var list in ReadAll(r, () =>
        {
            var (id, name, principal, created, modified) = (r.ReadInt32(), r.ReadString(), r.ReadInt32(), ReadDate(r), ReadDate(r));
            return new FullTextStoplist(id, name, principal, created, ReadAll(r, () => (r.ReadInt32(), r.ReadString()))) { ModifyDate = modified };
        }))
        {
            database.FullTextStoplists[list.Name] = list;
        }
        database.ChangeTracking = r.ReadBoolean()
            ? new DatabaseChangeTracking { RetentionPeriod = r.ReadInt32(), RetentionUnit = (ChangeRetentionUnit)r.ReadInt32(), AutoCleanup = r.ReadBoolean() }
            : null;
        foreach (var (name, first, last) in ReadAll(r, () => (r.ReadString(), BackupBinary.ReadInts(r), BackupBinary.ReadInts(r))))
        {
            if (!database.DdlTriggers.TryGetValue(name, out var trigger))
                throw new InvalidOperationException($"RESTORE didn't recreate the DDL trigger '{name}'.");
            trigger.FirstForEvents = first.Length == 0 ? null : [.. first];
            trigger.LastForEvents = last.Length == 0 ? null : [.. last];
        }
        for (var bound = r.ReadInt32(); bound > 0; bound--)
        {
            var alias = database.Schemas[r.ReadString()].AliasTypes[r.ReadString()];
            (alias.BoundDefault, alias.BoundRule) = ReadBindings(r, database);
        }
        database.ChangeDataCapture?.Forget();
        database.ChangeDataCapture = r.ReadBoolean() ? ChangeDataCapture.Read(r, simulation) : null;
    }

    private static byte[] CaptureTableFeatures(HeapTable table, Database database) => Written(w =>
    {
        WriteAll(w, table.XmlIndexes.Items, index =>
        {
            w.Write(index.Name);
            w.Write(index.ColumnOrdinal);
            w.Write(index.IsPrimary);
            BackupBinary.WriteNullable(w, index.UsingPrimaryIndexName);
            BackupBinary.WriteNullableInt(w, (int?)index.SecondaryType);
            w.Write(index.IndexId);
            w.Write(index.InternalTableObjectId);
            w.Write(index.FillFactor);
            w.Write(index.IsPadded);
            w.Write(index.AllowRowLocks);
            w.Write(index.AllowPageLocks);
            w.Write(index.IsDisabled);
            w.Write(index.NodeIndexId);
        });
        WriteAll(w, table.SpatialIndexes.Items, index =>
        {
            w.Write(index.ObjectId);
            w.Write(index.Name);
            w.Write(index.IndexId);
            w.Write(index.ColumnOrdinal);
            w.Write((int)index.Kind);
            w.Write(index.TessellationScheme);
            WriteNullable(w, index.BoundingBoxXmin);
            WriteNullable(w, index.BoundingBoxYmin);
            WriteNullable(w, index.BoundingBoxXmax);
            WriteNullable(w, index.BoundingBoxYmax);
            BackupBinary.WriteNullableInt(w, index.Level1Grid);
            BackupBinary.WriteNullableInt(w, index.Level2Grid);
            BackupBinary.WriteNullableInt(w, index.Level3Grid);
            BackupBinary.WriteNullableInt(w, index.Level4Grid);
            BackupBinary.WriteNullableInt(w, index.CellsPerObject);
            w.Write(index.IsDisabled);
        });
        WriteAll(w, table.JsonIndexes.Items, index =>
        {
            w.Write(index.Name);
            w.Write(index.ColumnOrdinal);
            w.Write(index.IndexId);
            WriteAll(w, index.Paths, w.Write);
            w.Write(index.FillFactor);
            w.Write(index.IsPadded);
            w.Write(index.AllowRowLocks);
            w.Write(index.AllowPageLocks);
            w.Write(index.OptimizeForArraySearch);
            w.Write(index.InternalTableObjectId);
            w.Write(index.CreateDate.Ticks);
            w.Write(index.IsDisabled);
        });
        WriteAll(w, table.VectorIndexes.Items, index =>
        {
            w.Write(index.Name);
            w.Write(index.ColumnOrdinal);
            w.Write(index.IndexId);
            w.Write(index.Metric);
            w.Write(index.StartId);
        });
        w.Write(table.FullTextIndex is not null);
        if (table.FullTextIndex is { } fullText)
        {
            w.Write(fullText.CatalogId);
            w.Write(fullText.KeyIndexName);
            w.Write(fullText.UniqueIndexId);
            WriteAll(w, fullText.Columns.Items, column =>
            {
                w.Write(column.ColumnId);
                w.Write(column.LanguageId);
                BackupBinary.WriteNullableInt(w, column.TypeColumnId);
            });
            BackupBinary.WriteInts(w, [.. fullText.InternalTableObjectIds]);
            w.Write(fullText.CreateDate.Ticks);
            w.Write(fullText.IsEnabled);
            w.Write((int)fullText.ChangeTracking);
            w.Write(fullText.StoplistOff);
            BackupBinary.WriteNullable(w, fullText.Stoplist?.Name);
            fullText.WriteDocumentIds(w);
        }
        w.Write(table.ChangeTracking is not null);
        table.ChangeTracking?.Write(w, table);
        w.Write(table.PeriodColumns is not null);
        if (table.PeriodColumns is { } period)
        {
            w.Write(period.StartOrdinal);
            w.Write(period.EndOrdinal);
        }
        w.Write(table.PeriodInheritedFromBase);
        w.Write(table.IsHistoryTable);
        w.Write(table.HistoryRetentionPeriod);
        w.Write((int)table.HistoryRetentionUnit);
        WriteTableName(w, table.SystemVersioning, database);
        w.Write(table.NextGraphId);
        WriteAll(w, table.EdgeConstraints.Items, edge =>
        {
            w.Write(edge.Name);
            w.Write(edge.ObjectId);
            WriteAll(w, edge.Clauses, clause =>
            {
                WriteTableName(w, clause.From, database);
                WriteTableName(w, clause.To, database);
            });
            w.Write(edge.CascadeOnDelete);
            w.Write(edge.IsSystemNamed);
            w.Write(edge.CreateDate.Ticks);
            w.Write(edge.ModifyDate.Ticks);
            w.Write(edge.IsNotTrusted);
            w.Write(edge.IsDisabled);
        });
        foreach (var column in table.Columns)
            WriteBindings(w, column.BoundDefault, column.BoundRule);
        w.Write(table.IsMsShipped);
        w.Write(table.IsCaptureTable);
        WriteAll(w, table.CaptureInstances, instance =>
        {
            w.Write(instance.Name);
            WriteTableName(w, instance.ChangeTable, database);
            BackupBinary.WriteInts(w, instance.ColumnIds);
            BackupBinary.WriteNullable(w, instance.RoleName);
        });
    });

    private static void WriteTableName(BinaryWriter w, HeapTable? table, Database database)
    {
        w.Write(table is not null);
        if (table is null)
            return;
        w.Write(database.Schemas.Select(static pair => pair.Value).First(schema => schema.SchemaId == table.SchemaId).Name);
        w.Write(table.Name);
    }

    private static HeapTable? ReadTable(BinaryReader r, Database database)
    {
        if (!r.ReadBoolean())
            return null;
        var (schemaName, name) = (r.ReadString(), r.ReadString());
        return database.Schemas.TryGetValue(schemaName, out var schema) && schema.HeapTables.TryGetValue(name, out var table)
            ? table
            : throw new InvalidOperationException($"RESTORE didn't recreate the table [{schemaName}].[{name}].");
    }

    /// <summary>Puts a table's features back, every table of the database standing already.</summary>
    private static void ApplyTableFeatures(Database database, HeapTable table, byte[] features)
    {
        using var r = new BinaryReader(new MemoryStream(features), Encoding.UTF8);
        table.XmlIndexes.Refill(ReadAll(r, () => new XmlIndex(r.ReadString(), r.ReadInt32(), r.ReadBoolean(), BackupBinary.ReadNullable(r), (XmlSecondaryIndexType?)BackupBinary.ReadNullableInt(r), r.ReadInt32(), r.ReadInt32())
        {
            FillFactor = r.ReadByte(),
            IsPadded = r.ReadBoolean(),
            AllowRowLocks = r.ReadBoolean(),
            AllowPageLocks = r.ReadBoolean(),
            IsDisabled = r.ReadBoolean(),
            NodeIndexId = r.ReadInt32(),
        }));
        table.SpatialIndexes.Refill(ReadAll(r, () => new SpatialIndex(r.ReadInt32(), r.ReadString(), r.ReadInt32(), r.ReadInt32(), (SpatialIndexKind)r.ReadInt32(), r.ReadString(),
            ReadNullableDouble(r), ReadNullableDouble(r), ReadNullableDouble(r), ReadNullableDouble(r),
            (short?)BackupBinary.ReadNullableInt(r), (short?)BackupBinary.ReadNullableInt(r), (short?)BackupBinary.ReadNullableInt(r), (short?)BackupBinary.ReadNullableInt(r), BackupBinary.ReadNullableInt(r))
        {
            IsDisabled = r.ReadBoolean(),
        }));
        table.JsonIndexes.Refill(ReadAll(r, () => new JsonIndex(r.ReadString(), r.ReadInt32(), r.ReadInt32(), ReadAll(r, r.ReadString), r.ReadByte(), r.ReadBoolean(), r.ReadBoolean(), r.ReadBoolean(), r.ReadBoolean(), r.ReadInt32(), ReadDate(r))
        {
            IsDisabled = r.ReadBoolean(),
        }));
        table.VectorIndexes.Refill(ReadAll(r, () => new VectorIndex(r.ReadString(), r.ReadInt32(), r.ReadInt32(), r.ReadString(), r.ReadString())));
        table.FullTextIndex = null;
        if (r.ReadBoolean())
        {
            var fullText = new FullTextIndex(r.ReadInt32(), r.ReadString(), r.ReadInt32(), [.. ReadAll(r, () => new FullTextIndexColumn(r.ReadInt32(), r.ReadInt32(), BackupBinary.ReadNullableInt(r)))])
            {
                InternalTableObjectIds = BackupBinary.ReadInts(r),
                CreateDate = ReadDate(r),
                IsEnabled = r.ReadBoolean(),
                ChangeTracking = (FullTextChangeTracking)r.ReadInt32(),
                StoplistOff = r.ReadBoolean(),
                Stoplist = BackupBinary.ReadNullable(r) is { } stoplist ? database.FullTextStoplists[stoplist] : null,
            };
            fullText.ReadDocumentIds(r);
            table.FullTextIndex = fullText;
        }
        table.ChangeTracking = r.ReadBoolean() ? TableChangeTracking.Read(r, table) : null;
        table.PeriodColumns = r.ReadBoolean() ? (r.ReadInt32(), r.ReadInt32()) : null;
        table.PeriodInheritedFromBase = r.ReadBoolean();
        table.IsHistoryTable = r.ReadBoolean();
        table.HistoryRetentionPeriod = r.ReadInt32();
        table.HistoryRetentionUnit = (HistoryRetentionUnit)r.ReadInt32();
        table.SystemVersioning = ReadTable(r, database);
        table.NextGraphId = r.ReadInt64();
        table.EdgeConstraints.Refill(ReadAll(r, () => new EdgeConstraint(r.ReadString(), r.ReadInt32(), ReadAll(r, () => (ReadTable(r, database)!, ReadTable(r, database)!)), r.ReadBoolean(), r.ReadBoolean(), ReadDate(r))
        {
            ModifyDate = ReadDate(r),
            IsNotTrusted = r.ReadBoolean(),
            IsDisabled = r.ReadBoolean(),
        }));
        foreach (var column in table.Columns)
        {
            var (bound, rule) = ReadBindings(r, database);
            if (bound is not null || column.BoundDefault is not null)
                column.Default = bound?.Expression;
            (column.BoundDefault, column.BoundRule) = (bound, rule);
        }
        table.IsMsShipped = r.ReadBoolean();
        table.IsCaptureTable = r.ReadBoolean();
        table.CaptureInstances = ReadAll(r, () => new CaptureInstance(r.ReadString(), ReadTable(r, database)!, BackupBinary.ReadInts(r), BackupBinary.ReadNullable(r)));
    }
}
