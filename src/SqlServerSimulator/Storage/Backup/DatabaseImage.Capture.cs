using System.Globalization;
using System.Text;
using SqlServerSimulator.Schemas;

namespace SqlServerSimulator.Storage.Backup;

// Capture: what BACKUP DATABASE writes. The caller holds a shared lock on every
// table, so the rows read here are committed and no definition changes under it.
partial class DatabaseImage
{
    /// <summary>
    /// Captures <paramref name="database"/>. A feature the image can't carry
    /// yet raises <see cref="NotSupportedException"/> naming it, so a backup
    /// never silently loses part of a database.
    /// </summary>
    /// <param name="database">The database.</param>
    /// <param name="conversations">The simulation's conversation state, whose endpoints, groups and held messages of the database the image carries.</param>
    public static DatabaseImage Capture(Database database, BrokerRuntime? conversations) => Capture(database, rows: true, conversations);

    /// <summary><see cref="Capture(Database, BrokerRuntime)"/>, without the rows when <paramref name="rows"/> is false.</summary>
    internal static DatabaseImage Capture(Database database, bool rows, BrokerRuntime? conversations = null)
    {
        RejectUnsupported(database);
        var image = new DatabaseImage
        {
            DatabaseName = database.Name,
            CollationName = database.CollationName,
            OwnerLoginName = database.OwnerLoginName,
            DatabaseGuid = database.DatabaseGuid,
            RecoveryForkGuid = database.RecoveryForkGuid,
            CompatibilityLevel = (int)database.CompatibilityLevel,
            AllowSnapshotIsolation = database.AllowSnapshotIsolation,
            ReadCommittedSnapshot = database.ReadCommittedSnapshot,
            RecursiveTriggers = database.RecursiveTriggers,
            Trustworthy = database.Trustworthy,
            CrossDatabaseChaining = database.CrossDatabaseChaining,
            IsReadOnly = database.IsReadOnly,
            BrokerEnabled = database.BrokerEnabled,
            FullTextDisabled = database.FullTextDisabled,
            RecoveryModel = (byte)database.RecoveryModel,
            PageVerify = database.PageVerify,
            DelayedDurability = database.DelayedDurability,
            FileStreamNonTransactedAccess = database.FileStreamNonTransactedAccess,
            UserAccess = database.UserAccess,
            Switches = (int)database.Switches,
            TargetRecoveryTimeSeconds = database.TargetRecoveryTimeSeconds,
            LastGoodCheckDbTicks = database.LastGoodCheckDbUtc?.Ticks ?? 0,
            DefaultFilegroupId = database.DefaultFilegroupId,
            MemoryOptimizedFilegroupId = database.MemoryOptimizedFilegroupId,
            FileStreamDirectoryName = database.FileStreamDirectoryName,
            Counters = database.CaptureCounters(),
            QueryStore = database.QueryStore.Copy(),
        };
        var scoped = DatabaseScopedConfiguration.Options.Length;
        image.ScopedPrimary = new string[scoped];
        image.ScopedSecondary = new string?[scoped];
        for (var i = 0; i < scoped; i++)
        {
            image.ScopedPrimary[i] = database.ScopedConfiguration.Primary(i);
            image.ScopedSecondary[i] = database.ScopedConfiguration.Secondary(i);
        }
        foreach (var file in database.FilesInOrder())
        {
            image.Files.Add(new DatabaseFile(file.FileId, file.IsLog, file.Name, file.PhysicalName, file.DataSpaceId,
                file.SizePages, file.MaxSizePages, file.Growth, file.IsPercentGrowth, file.IsContainer));
        }
        lock (database.Filegroups)
        {
            foreach (var (name, id) in database.Filegroups)
                image.Filegroups.Add((name, id));
            image.ReadOnlyFilegroups = [.. database.ReadOnlyFilegroups];
            image.AutogrowAllFilesFilegroups = [.. database.AutogrowAllFilesFilegroups];
        }
        foreach (var (schemaId, ownerId) in database.FixedRoleSchemaOwners)
            image.FixedRoleSchemaOwners.Add((schemaId, ownerId));
        image.FormerTypeNames.AddRange(database.FormerTypeNames.Items);
        foreach (var (_, principal) in database.Principals)
        {
            image.Principals.Add(new DatabasePrincipal(principal.PrincipalId, principal.Name, principal.TypeCode, principal.TypeDescription,
                principal.IsFixedRole, principal.CreateDate, principal.LoginName, principal.SecurityIdentifierString)
            {
                LoginPrincipalId = principal.LoginPrincipalId,
                DefaultSchemaName = principal.DefaultSchemaName,
                PasswordHash = principal.PasswordHash,
                OwningPrincipalId = principal.OwningPrincipalId,
                LoginSid = principal.LoginSid,
            });
        }
        foreach (var permission in database.Permissions)
            image.Permissions.Add(permission);
        image.RoleMembers.AddRange(database.RoleMembers);
        foreach (var (key, value) in database.ExtendedProperties)
            image.ExtendedProperties.Add((key, value));
        image.CaptureKeys(database);
        image.CapturePlanGuides(database);
        image.CaptureAuditSpecifications(database);
        image.CapturePartitioning(database);
        image.CaptureBroker(database, conversations);
        image.CaptureFeatures(database);

        foreach (var schema in database.Schemas.Select(static pair => pair.Value).OrderBy(static schema => schema.SchemaId))
        {
            image.Schemas.Add((schema.Name, schema.SchemaId, schema.PrincipalId));
            image.CaptureSchema(database, schema, rows);
        }
        foreach (var (_, trigger) in database.DdlTriggers)
        {
            image.AddModuleStep(trigger, null);
            image.AddObject(trigger, null);
        }
        return image;
    }

    /// <summary>Refuses the features <see cref="Populate"/> can't rebuild yet.</summary>
    private static void RejectUnsupported(Database database)
    {
        static NotSupportedException Unsupported(string feature) =>
            new($"BACKUP DATABASE of a database holding {feature} isn't modeled by the simulator.");

        if (!database.Assemblies.IsEmptyLockFree())
            throw Unsupported("CLR assemblies");
        foreach (var (_, trigger) in database.DdlTriggers)
        {
            if (trigger.ClrEntry is not null)
                throw Unsupported($"the CLR trigger '{trigger.Name}'");
        }
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
                RejectUnsupportedTable(table, Unsupported);
            foreach (var obj in schema.SchemaObjects())
            {
                switch (obj)
                {
                    case Procedure { ClrEntry: not null } or Trigger { ClrEntry: not null } or ClrFunction:
                        throw Unsupported($"the CLR module '{obj.Name}'");
                }
            }
        }
    }

    private static void RejectUnsupportedTable(HeapTable table, Func<string, NotSupportedException> unsupported)
    {
        var name = table.Name;
        // A graph table's internal columns are named by a digest of its name,
        // which one renamed since doesn't have.
        if (table.GraphKind != GraphTableKind.None
            && !GraphColumns.Create(table.GraphKind, name, table.Names).Select(static column => column.Name).SequenceEqual(table.Columns.Where(static column => column.GraphKind != GraphColumnKind.None).Select(static column => column.Name)))
        {
            throw unsupported($"the graph table '{name}', renamed since it was made,");
        }
        foreach (var column in table.Columns)
        {
            if (column.GeneratedAs is not (GeneratedAlwaysAsRow.None or GeneratedAlwaysAsRow.Start or GeneratedAlwaysAsRow.End) || (column.IsHidden && column.GeneratedAs == GeneratedAlwaysAsRow.None && column.GraphKind == GraphColumnKind.None))
                throw unsupported($"the GENERATED ALWAYS column '{name}.{column.Name}'");
            if (column.Type is ClrUdtSqlType)
                throw unsupported($"the CLR-typed column '{name}.{column.Name}'");
        }
    }

    private void CaptureSchema(Database database, Schema schema, bool rows)
    {
        foreach (var (_, alias) in schema.AliasTypes)
        {
            this.Steps.Add(new ReplayStep
            {
                Sql = $"CREATE TYPE {Qualified(schema, alias.Name)} FROM {TypeSql(alias.UnderlyingType, alias.SpelledNumeric)} {(alias.IsNullable ? "NULL" : "NOT NULL")}",
                UserTypeIds = [alias.UserTypeId],
                CreateDate = alias.CreateDate,
            });
            this.Types.Add(new TypeImage { Id = alias.UserTypeId, OwnerPrincipalId = alias.OwnerPrincipalId, ModifyDate = alias.CreateDate });
        }
        foreach (var (_, collection) in schema.XmlSchemaCollections)
        {
            this.Steps.Add(new ReplayStep
            {
                Sql = $"CREATE XML SCHEMA COLLECTION {Qualified(schema, collection.Name)} AS {Parser.Tokens.Literal.Quote(collection.XsdText)}",
                XmlCollectionIds = [collection.Id],
                CreateDate = collection.CreateDate,
            });
            this.Types.Add(new TypeImage
            {
                Id = collection.Id,
                IsXmlSchemaCollection = true,
                OwnerPrincipalId = collection.PrincipalId,
                ModifyDate = collection.ModifyDate,
                XmlComponentSegments = [.. collection.Segments.SelectMany(static segment => (int[])[segment.Documents, segment.FirstComponentId])],
            });
        }
        foreach (var (_, sequence) in schema.Sequences)
        {
            this.Steps.Add(new ReplayStep
            {
                Sql = $"CREATE SEQUENCE {Qualified(schema, sequence.Name)} AS {TypeSql(sequence.DeclaredType, sequence.SpelledNumeric)}",
                SortKey = sequence.ObjectId,
                ObjectIds = [sequence.ObjectId],
                CreateDate = sequence.CreateDate,
            });
            this.AddObject(sequence, schema);
            lock (sequence.Gate)
            {
                this.Sequences.Add(new SequenceImage
                {
                    SchemaName = schema.Name,
                    Name = sequence.Name,
                    ObjectId = sequence.ObjectId,
                    StartValue = sequence.StartValue,
                    Increment = sequence.Increment,
                    MinValue = sequence.MinValue,
                    MaxValue = sequence.MaxValue,
                    Cycle = sequence.Cycle,
                    CacheSize = sequence.CacheSize,
                    CurrentValue = sequence.CurrentValue,
                    IsExhausted = sequence.IsExhausted,
                    LastUsedValue = sequence.LastUsedValue,
                });
            }
        }
        foreach (var (_, type) in schema.TableTypes)
        {
            this.Steps.Add(TableTypeStep(schema, type));
            this.AddObject(type, schema);
        }
        foreach (var (_, table) in schema.HeapTables)
            this.CaptureTable(database, schema, table, rows);
        foreach (var (_, view) in schema.Views)
        {
            this.AddModuleStep(view, schema);
            this.AddObject(view, schema);
            this.AddViewColumnRenames(view, schema);
            foreach (var index in view.Indexes)
                this.Steps.Add(IndexStep(schema, view.Name, view.OutputColumns, index));
        }
        foreach (var (_, function) in schema.Functions)
        {
            this.AddModuleStep(function, schema);
            this.AddObject(function, schema);
        }
        foreach (var (_, procedure) in schema.Procedures)
        {
            this.AddModuleStep(procedure, schema);
            this.AddObject(procedure, schema);
            // The group's numbered procedures, under its object id and after it.
            if (procedure.Numbered is { } numbered)
            {
                foreach (var (_, member) in numbered)
                    this.AddModuleStep(member, schema);
            }
        }
        foreach (var bindable in schema.Defaults.Select(static pair => (BindableObject)pair.Value).Concat(schema.Rules.Select(static pair => pair.Value)))
        {
            this.AddModuleStep(bindable, schema);
            this.AddObject(bindable, schema);
        }
        foreach (var (_, policy) in schema.SecurityPolicies)
        {
            this.Steps.Add(SecurityPolicyStep(database, schema, policy));
            this.AddObject(policy, schema);
        }
        foreach (var (_, trigger) in schema.Triggers)
        {
            this.AddModuleStep(trigger, schema);
            this.AddObject(trigger, schema);
        }
        foreach (var (_, synonym) in schema.Synonyms)
        {
            this.Steps.Add(new ReplayStep
            {
                Sql = $"CREATE SYNONYM {Qualified(schema, synonym.Name)} FOR {synonym.BaseObjectName}",
                SortKey = synonym.ObjectId,
                ObjectIds = [synonym.ObjectId],
                CreateDate = synonym.CreateDate,
            });
            this.AddObject(synonym, schema);
        }
    }

    private void AddModuleStep(SchemaObject module, Schema? schema)
    {
        var step = new ReplayStep
        {
            Sql = (module.DefinitionText ?? module.EncryptedText)!,
            DefaultSchema = schema?.Name,
            Name = schema is null ? null : module.Name,
            MayDrawMoreIds = true,
            SortKey = module.ObjectId,
            ObjectIds = ModuleObjectIds(module),
            UnboundObjectIds = module is MultiStatementTableValuedFunction multi ? [.. OwnedObjectIds(multi).Order(), multi.ObjectId, multi.ObjectId] : [],
            QuotedIdentifier = module.UsesQuotedIdentifier,
            AnsiNulls = module.UsesAnsiNulls,
            CreateDate = module.CreateDate,
        };
        if (module is Trigger { Parent: var parent } && schema is not null)
            (step.ParentSchema, step.ParentName) = (schema.Database.Schemas.EnumerateValues().First(candidate => candidate.SchemaId == parent.SchemaId).Name, parent.Name);
        NoteColumns(step, module);
        this.Steps.Add(step);
    }

    /// <summary>Has <paramref name="step"/> carry the columns <paramref name="module"/>, a view or inline function, was bound with.</summary>
    private static void NoteColumns(ReplayStep step, SchemaObject module)
    {
        if (module switch
        {
            View view => (view.BodyText, view.DefinedColumns ?? view.OutputColumns),
            InlineTableValuedFunction function => (function.BodyText, function.OutputColumns),
            _ => ((string, HeapColumn[])?)null,
        } is not var (body, columns) || step.Sql.LastIndexOf(body, StringComparison.Ordinal) is not (>= 0 and var at))
        {
            return;
        }
        var typed = columns.Select(static column => $"CAST(NULL AS {TypeSql(column.PlainType, column.SpelledNumeric)}){(column.Collation is { } collation ? " COLLATE " + collation : "")} AS {Quote(column.Name)}");
        step.UnboundSql = $"{step.Sql[..at]}SELECT {string.Join(", ", typed)} {step.Sql[(at + body.Length)..]}";
        step.Body = body;
        step.NullableColumns = Array.ConvertAll(columns, static column => column.Nullable);
        step.AliasTypeIds = Array.ConvertAll(columns, static column => column.AliasType?.UserTypeId ?? 0);
    }

    /// <summary>
    /// Whether <paramref name="module"/>, made again from its text, came back
    /// with the columns it was bound with: a <c>SELECT *</c> takes in a column
    /// its table has got since, and any other reads one retyped since, until
    /// the module is refreshed.
    /// </summary>
    private static bool KeptItsColumns(ReplayStep step, SchemaObject? module)
    {
        if (step.UnboundSql is null || module is null or View { IsSchemaBound: true } or UserDefinedFunction { IsSchemaBound: true })
            return true;
        var remade = new ReplayStep { Sql = step.Sql };
        NoteColumns(remade, module);
        return remade.UnboundSql == step.UnboundSql && remade.NullableColumns.AsSpan().SequenceEqual(step.NullableColumns) && remade.AliasTypeIds.AsSpan().SequenceEqual(step.AliasTypeIds);
    }

    /// <summary>The ids of the constraints of a multi-statement function's return table.</summary>
    private static IEnumerable<int> OwnedObjectIds(MultiStatementTableValuedFunction function) =>
        function.KeyConstraints.Select(static key => key.ObjectId)
            .Concat(function.CheckConstraints.Select(static check => check.ObjectId))
            .Concat(function.OutputColumns.Where(static column => column.DefaultConstraint is not null).Select(static column => column.DefaultConstraint!.ObjectId));

    /// <summary>
    /// The ids a module's <c>CREATE</c> draws, in order: binding a DML
    /// trigger's body draws two for its inserted and deleted tables ahead of
    /// the trigger's own, which are thrown away; a multi-statement function's
    /// return-table constraints take theirs ahead of the function's, with
    /// whatever its binding draws between them, so the whole range they span
    /// is served again.
    /// </summary>
    private static int[] ModuleObjectIds(SchemaObject module)
    {
        switch (module)
        {
            case Trigger:
                return [module.ObjectId, module.ObjectId, module.ObjectId];
            case MultiStatementTableValuedFunction function when function.KeyConstraints.Length != 0 || function.CheckConstraints.Length != 0
                || Array.Exists(function.OutputColumns, static column => column.DefaultConstraint is not null):
                {
                    int[] owned = [.. OwnedObjectIds(function), function.ObjectId];
                    var first = owned.Min();
                    return [.. Enumerable.Range(first, owned.Max() - first + 1)];
                }
            default:
                return [module.ObjectId];
        }
    }

    private void AddObject(SchemaObject obj, Schema? schema)
    {
        var image = new ObjectImage
        {
            SchemaName = schema?.Name,
            Name = obj.Name,
            ObjectId = obj.ObjectId,
            ModifyDate = obj.ModifyDate,
            OwnerPrincipalId = obj.OwnerPrincipalId,
            ExecuteAsPrincipalId = obj.ExecuteAsPrincipalId,
            IsStartup = obj is Procedure { IsStartup: true },
        };
        if (obj is Trigger trigger)
        {
            image.IsDisabled = trigger.IsDisabled;
            image.NotForReplication = trigger.NotForReplication;
            image.FirstForActions = (int)trigger.FirstForActions;
            image.LastForActions = (int)trigger.LastForActions;
        }
        else if (obj is DdlTrigger ddlTrigger)
        {
            image.IsDisabled = ddlTrigger.IsDisabled;
        }
        this.Objects.Add(image);
    }

    private void CaptureTable(Database database, Schema schema, HeapTable table, bool rows)
    {
        var image = new TableImage
        {
            SchemaName = schema.Name,
            Name = table.Name,
            ObjectId = table.ObjectId,
            ModifyDate = table.ModifyDate,
            OwnerPrincipalId = table.OwnerPrincipalId,
            UsesAnsiNulls = table.UsesAnsiNulls,
            LockEscalation = table.LockEscalation,
            FilegroupId = table.FilegroupId,
            LobFilegroupId = table.LobFilegroupId,
            HeapDataCompression = table.HeapDataCompression,
            HeapXmlCompression = table.HeapXmlCompression,
            PageCompressed = table.PageCompressed,
            TextInRowLimit = table.TextInRowLimit,
            LargeValueTypesOutOfRow = table.LargeValueTypesOutOfRow,
            Features = CaptureTableFeatures(table, database),
            LockOnBulkLoad = table.LockOnBulkLoad,
            HeapAllowRowLocks = table.HeapAllowRowLocks,
            HeapAllowPageLocks = table.HeapAllowPageLocks,
            HeapFillFactor = table.HeapFillFactor,
            HeapIsPadded = table.HeapIsPadded,
            KeysMayExceedLimit = table.KeysMayExceedLimit,
            MaxColumnIdUsed = table.MaxColumnIdUsed,
            RowsetIds = table.RowsetIds,
            Placement = CapturePlacement(table.Partitioning, table.HeapPartitionDataCompression, table.HeapPartitionXmlCompression),
        };
        foreach (var column in table.Columns)
        {
            image.Columns.Add((column.ColumnId, column.IsAnsiPaddingOff, column.IsUntypedNull));
            if (column.Identity is { } identity)
                (image.IdentityHighWaterMark, image.IdentityReseededStart) = identity.ReseedSnapshot();
        }

        var qualified = Qualified(schema, table.Name);
        var sql = new StringBuilder("CREATE TABLE ").Append(qualified).Append(" (");
        var defaultIds = new List<int>();
        var checkIds = new List<int>();
        // A column's CHECK declared with the table goes inline; another over
        // the same column, which CREATE TABLE takes beside the columns alone,
        // and one added later run as an ALTER TABLE of their own, which reads
        // the single column each checks as its column all the same.
        var columnChecks = table.CheckConstraints
            .Where(check => check.InlineColumn is not null && check.CreateDate == table.CreateDate)
            .DistinctBy(static check => check.InlineColumn!, database.Collation).ToList();
        for (var c = 0; c < table.Columns.Length; c++)
        {
            var column = table.Columns[c];
            if (column.GraphKind != GraphColumnKind.None)
                continue;
            if (sql[^1] != '(')
                _ = sql.Append(", ");
            AppendColumn(sql, column, database);
            if (column.DefaultConstraint is { } columnDefault)
            {
                image.Defaults.Add(new ConstraintState
                {
                    Name = column.Name,
                    IsSystemNamed = columnDefault.IsSystemNamed,
                    ModifyDate = columnDefault.ModifyDate,
                });
                if (columnDefault.CreateDate == table.CreateDate)
                {
                    _ = sql.Append(" CONSTRAINT ").Append(Quote(columnDefault.Name)).Append(" DEFAULT ").Append(columnDefault.Definition);
                    defaultIds.Add(columnDefault.ObjectId);
                }
                else
                {
                    this.Steps.Add(new ReplayStep
                    {
                        Sql = $"ALTER TABLE {qualified} ADD CONSTRAINT {Quote(columnDefault.Name)} DEFAULT {columnDefault.Definition} FOR {Quote(column.Name)}",
                        SortKey = columnDefault.ObjectId,
                        ObjectIds = [columnDefault.ObjectId],
                        CreateDate = columnDefault.CreateDate,
                    });
                }
            }
            foreach (var check in columnChecks)
            {
                if (database.Collation.Equals(check.InlineColumn, column.Name))
                {
                    _ = sql.Append(" CONSTRAINT ").Append(Quote(check.Name)).Append(" CHECK ").Append(CheckDefinition(check));
                    checkIds.Add(check.ObjectId);
                }
            }
        }

        // The keys declared with the table, in its id order: the clustered one
        // first, then the rest in reverse declaration order (see
        // Simulation.AllocateDeclarationObjectIds), so each comes back under its id.
        // A memory-optimized table takes its keys and indexes in its CREATE alone.
        var inlineKeys = table.KeyConstraints.Where(key => table.IsMemoryOptimized || key.CreateDate == table.CreateDate).ToList();
        foreach (var key in inlineKeys)
            _ = sql.Append(", ").Append(KeySql(table, key));
        var keyIds = new List<int>();
        var clustered = inlineKeys.FindIndex(static key => key.IsClustered);
        if (clustered >= 0)
            keyIds.Add(inlineKeys[clustered].ObjectId);
        // The index real keeps over a graph table's graph_id is declared last.
        var graphIndex = table.GraphKind == GraphTableKind.None ? null : table.Indexes.Find(index => index.KeyColumns is [{ } key] && table.Columns[key.ColumnOrdinal].GraphKind == GraphColumnKind.GraphId);
        if (graphIndex is not null)
            keyIds.Add(graphIndex.ObjectId);
        if (table.IsMemoryOptimized)
        {
            foreach (var index in table.Indexes)
                _ = sql.Append(", ").Append(InlineIndexSql(table, index));
            keyIds.AddRange(table.Indexes.Items.Reverse().Select(static index => index.ObjectId));
        }
        for (var k = inlineKeys.Count - 1; k >= 0; k--)
        {
            if (k != clustered)
                keyIds.Add(inlineKeys[k].ObjectId);
        }
        if (table.PeriodColumns is { } period && !table.PeriodInheritedFromBase)
            _ = sql.Append(", PERIOD FOR SYSTEM_TIME (").Append(ColumnList(table.Columns, [period.StartOrdinal, period.EndOrdinal])).Append(')');
        // An edge table of no columns of its own has no list.
        _ = (sql[^1] == '(' ? sql.Remove(sql.Length - 2, 2) : sql.Append(')')).Append(table.GraphKind switch
        {
            GraphTableKind.Node => " AS NODE",
            GraphTableKind.Edge => " AS EDGE",
            _ => "",
        });
        if (table.IsMemoryOptimized)
            _ = sql.Append(" WITH (MEMORY_OPTIMIZED = ON, DURABILITY = ").Append(table.Durability == 0 ? "SCHEMA_AND_DATA)" : "SCHEMA_ONLY)");
        this.Steps.Add(new ReplayStep
        {
            Sql = sql.ToString(),
            SortKey = table.ObjectId,
            ObjectIds = [.. defaultIds, .. keyIds, .. checkIds, table.ObjectId],
            AnsiNulls = table.UsesAnsiNulls,
            CreateDate = table.CreateDate,
        });

        foreach (var key in table.KeyConstraints)
        {
            var keyState = CaptureIndexState(key.Name, key.IndexId, key.FillFactor, key.IsPadded, key.AllowRowLocks, key.AllowPageLocks,
                key.OptimizeForSequentialKey, key.DataCompression, key.XmlCompression, key.StatisticsNoRecompute, key.IsDisabled,
                key.FilegroupId, key.KeyMayExceedLimit, key.IgnoreDupKey, key.Statistics, key.ModifyDate);
            keyState.Placement = CapturePlacement(key.Partitioning, key.PartitionDataCompression, key.PartitionXmlCompression);
            image.Keys.Add(keyState);
            if (key.CreateDate != table.CreateDate && !table.IsMemoryOptimized)
            {
                this.Steps.Add(new ReplayStep
                {
                    Sql = $"ALTER TABLE {qualified} ADD {KeySql(table, key)}",
                    SortKey = key.ObjectId,
                    ObjectIds = [key.ObjectId],
                    CreateDate = key.CreateDate,
                });
            }
        }
        foreach (var check in table.CheckConstraints)
        {
            image.Checks.Add(new ConstraintState
            {
                Name = check.Name,
                IsSystemNamed = check.IsSystemNamed,
                IsNotTrusted = check.IsNotTrusted,
                NotForReplication = check.NotForReplication,
                IsDisabled = check.IsDisabled,
                Definition = check.Definition,
                ModifyDate = check.ModifyDate,
            });
            if (!columnChecks.Contains(check))
            {
                this.Steps.Add(new ReplayStep
                {
                    Sql = $"ALTER TABLE {qualified} ADD CONSTRAINT {Quote(check.Name)} CHECK {CheckDefinition(check)}",
                    SortKey = check.ObjectId,
                    ObjectIds = [check.ObjectId],
                    AnsiNulls = table.UsesAnsiNulls,
                    CreateDate = check.CreateDate,
                });
            }
        }
        foreach (var index in table.Indexes)
        {
            var indexState = CaptureIndexState(index.Name, index.IndexId, index.FillFactor, index.IsPadded, index.AllowRowLocks, index.AllowPageLocks,
                index.OptimizeForSequentialKey, index.DataCompression, index.XmlCompression, index.StatisticsNoRecompute, index.IsDisabled,
                index.FilegroupId, index.KeyMayExceedLimit, index.IgnoreDupKey, index.Statistics, default);
            indexState.Placement = CapturePlacement(index.Partitioning, index.PartitionDataCompression, index.PartitionXmlCompression);
            image.Indexes.Add(indexState);
            if (index != graphIndex && !table.IsMemoryOptimized)
                this.Steps.Add(IndexStep(schema, table.Name, table.Columns, index));
        }
        foreach (var index in table.HypotheticalIndexes)
        {
            var hypothetical = IndexStep(schema, table.Name, table.Columns, index);
            hypothetical.Sql += " WITH STATISTICS_ONLY = -1";
            this.Steps.Add(hypothetical);
        }
        foreach (var statistic in table.UserStatistics)
        {
            image.Statistics.Add(new StatisticState
            {
                Name = statistic.Name,
                StatsId = statistic.StatsId,
                AutoCreated = statistic.AutoCreated,
                NoRecompute = statistic.NoRecompute,
                AutoDrop = statistic.Statistics.AutoDrop,
                HasPersistedSample = statistic.Statistics.HasPersistedSample,
                HasStatistics = statistic.Statistics.Snapshot is not null,
                CreateDate = statistic.CreateDate,
                Columns = statistic.ColumnFullOrdinals,
                FilterDefinition = statistic.FilterDefinition,
            });
            var columns = string.Join(", ", statistic.ColumnFullOrdinals.Select(ordinal => Quote(table.Columns[ordinal].Name)));
            var filter = statistic.FilterDefinition is { } definition ? $" WHERE {Unwrap(definition)}" : "";
            this.Steps.Add(new ReplayStep
            {
                Sql = $"CREATE STATISTICS {Quote(statistic.Name)} ON {qualified} ({columns}){filter}",
                Phase = ReplayPhase.Statistics,
                SortKey = table.ObjectId,
                AnsiNulls = table.UsesAnsiNulls,
                CreateDate = statistic.CreateDate,
            });
        }
        foreach (var foreignKey in table.OutgoingForeignKeys)
        {
            image.ForeignKeys.Add(new ConstraintState
            {
                Name = foreignKey.Name,
                IsSystemNamed = foreignKey.IsSystemNamed,
                IsNotTrusted = foreignKey.IsNotTrusted,
                NotForReplication = foreignKey.NotForReplication,
                IsDisabled = foreignKey.IsDisabled,
                ModifyDate = foreignKey.ModifyDate,
                KeyIndexId = foreignKey.KeyIndexId,
            });
            var referenced = foreignKey.ReferencedTable;
            var referencedSchema = database.Schemas.Select(static pair => pair.Value).First(candidate => candidate.SchemaId == referenced.SchemaId);
            this.Steps.Add(new ReplayStep
            {
                Sql = $"ALTER TABLE {qualified} WITH NOCHECK ADD CONSTRAINT {Quote(foreignKey.Name)} FOREIGN KEY ({ColumnList(table.Columns, foreignKey.ChildColumnOrdinals)}) "
                    + $"REFERENCES {Qualified(referencedSchema, referenced.Name)} ({ColumnList(referenced.Columns, foreignKey.ReferencedColumnOrdinals)}) "
                    + $"ON DELETE {ActionSql(foreignKey.DeleteAction)} ON UPDATE {ActionSql(foreignKey.UpdateAction)}",
                Phase = ReplayPhase.ForeignKeys,
                SortKey = foreignKey.ObjectId,
                ObjectIds = [foreignKey.ObjectId],
                CreateDate = foreignKey.CreateDate,
            });
        }
        foreach (var column in table.Columns)
        {
            if (column.Sensitivity is { } sensitivity)
            {
                this.Steps.Add(new ReplayStep
                {
                    Sql = $"ADD SENSITIVITY CLASSIFICATION TO {qualified}.{Quote(column.Name)} WITH ({sensitivity.OptionsSql})",
                    Phase = ReplayPhase.ForeignKeys,
                    SortKey = table.ObjectId,
                    CreateDate = table.CreateDate,
                });
            }
        }
        // A table that is durable in its definition alone keeps no rows through a restore.
        if (rows && table.Durability == 0)
            CaptureRows(table, image);
        this.Tables.Add(image);
    }

    /// <summary>
    /// The renames that give a view's columns what <c>sp_rename</c> called them,
    /// as its definition doesn't. Each goes by way of a name no other has, for
    /// the sake of two that changed places.
    /// </summary>
    private void AddViewColumnRenames(View view, Schema schema)
    {
        if (view.DefinedColumns is not { } defined)
            return;
        List<(string From, string To)> first = [], then = [];
        for (var i = 0; i < defined.Length; i++)
        {
            if (string.Equals(defined[i].Name, view.OutputColumns[i].Name, StringComparison.Ordinal))
                continue;
            var between = $"{view.ObjectId}~{i}";
            first.Add((defined[i].Name, between));
            then.Add((between, view.OutputColumns[i].Name));
        }
        foreach (var (from, to) in first.Concat(then))
        {
            this.Steps.Add(new ReplayStep
            {
                Sql = $"EXEC sys.sp_rename {Literal($"{Qualified(schema, view.Name)}.{Quote(from)}")}, {Literal(to)}, 'COLUMN'",
                Phase = ReplayPhase.Definitions,
                SortKey = view.ObjectId,
                CreateDate = view.CreateDate,
            });
        }

        static string Literal(string text) => $"N'{text.Replace("'", "''", StringComparison.Ordinal)}'";
    }

    private static void CaptureRows(HeapTable table, TableImage image)
    {
        using var rows = new MemoryStream();
        var count = 0;
        foreach (var row in table.Heap.EnumerateRows())
        {
            BackupRowCodec.WriteRow(table.StoredColumns, RowDecoder.DecodeRow(table.StoredColumns, row, table.Heap), rows);
            count++;
        }
        image.Rows = rows.ToArray();
        image.RowCount = count;
    }

    private static IndexState CaptureIndexState(string name, int indexId, byte fillFactor, bool isPadded, bool allowRowLocks, bool allowPageLocks,
        bool optimizeForSequentialKey, byte dataCompression, bool xmlCompression, bool statisticsNoRecompute, bool isDisabled,
        int filegroupId, bool keyMayExceedLimit, bool ignoreDupKey, StatisticsState statistics, DateTime modifyDate) => new()
        {
            Name = name,
            IndexId = indexId,
            FillFactor = fillFactor,
            IsPadded = isPadded,
            AllowRowLocks = allowRowLocks,
            AllowPageLocks = allowPageLocks,
            OptimizeForSequentialKey = optimizeForSequentialKey,
            DataCompression = dataCompression,
            XmlCompression = xmlCompression,
            StatisticsNoRecompute = statisticsNoRecompute,
            IsDisabled = isDisabled,
            FilegroupId = filegroupId,
            KeyMayExceedLimit = keyMayExceedLimit,
            IgnoreDupKey = ignoreDupKey,
            AutoDrop = statistics.AutoDrop,
            HasPersistedSample = statistics.HasPersistedSample,
            HasStatistics = statistics.Snapshot is not null,
            ModifyDate = modifyDate,
        };

    private static ReplayStep IndexStep(Schema schema, string tableName, HeapColumn[] columns, Index index)
    {
        var sql = new StringBuilder("CREATE ");
        if (index.IsColumnstore)
        {
            _ = sql.Append(index.IsClustered ? "CLUSTERED" : "NONCLUSTERED").Append(" COLUMNSTORE INDEX ").Append(Quote(index.Name)).Append(" ON ").Append(Qualified(schema, tableName));
            if (!index.IsClustered)
                _ = sql.Append(" (").Append(ColumnList(columns, index.IncludedColumnOrdinals)).Append(')');
            if (index.ColumnstoreOrder.Length != 0)
                _ = sql.Append(" ORDER (").Append(ColumnList(columns, index.ColumnstoreOrder)).Append(')');
            if (index.FilterDefinition is { } rows)
                _ = sql.Append(" WHERE ").Append(Unwrap(rows));
            if (index.CompressionDelay != 0)
                _ = sql.Append(" WITH (COMPRESSION_DELAY = ").Append(CultureInfo.InvariantCulture, $"{index.CompressionDelay})");
            return new ReplayStep { Sql = sql.ToString(), SortKey = index.ObjectId, ObjectIds = [index.ObjectId] };
        }
        if (index.IsUnique)
            _ = sql.Append("UNIQUE ");
        _ = sql.Append(index.IsClustered ? "CLUSTERED" : "NONCLUSTERED").Append(" INDEX ").Append(Quote(index.Name))
            .Append(" ON ").Append(Qualified(schema, tableName)).Append(" (")
            .Append(string.Join(", ", index.KeyColumns.Select(key => Quote(columns[key.ColumnOrdinal].Name) + (key.IsDescending ? " DESC" : " ASC"))))
            .Append(')');
        if (index.IncludedColumnOrdinals.Length != 0)
            _ = sql.Append(" INCLUDE (").Append(ColumnList(columns, index.IncludedColumnOrdinals)).Append(')');
        if (index.FilterDefinition is { } filter)
            _ = sql.Append(" WHERE ").Append(Unwrap(filter));
        return new ReplayStep
        {
            Sql = sql.ToString(),
            SortKey = index.ObjectId,
            ObjectIds = [index.ObjectId],
        };
    }

    private static ReplayStep TableTypeStep(Schema schema, TableType type)
    {
        var database = schema.Database;
        var sql = new StringBuilder("CREATE TYPE ").Append(Qualified(schema, type.Name)).Append(" AS TABLE (");
        var defaultIds = new List<int>();
        var shape = type.CatalogShape;
        for (var c = 0; c < type.Columns.Length; c++)
        {
            var column = type.Columns[c];
            if (c > 0)
                _ = sql.Append(", ");
            AppendColumn(sql, column, database);
            if (column.DefaultConstraint is { } columnDefault)
            {
                if (!columnDefault.IsSystemNamed)
                    _ = sql.Append(" CONSTRAINT ").Append(Quote(columnDefault.Name));
                _ = sql.Append(" DEFAULT ").Append(columnDefault.Definition);
                defaultIds.Add(columnDefault.ObjectId);
            }
            for (var k = 0; k < type.PendingChecks.Length; k++)
            {
                var check = type.PendingChecks[k];
                if (check.InlineColumn is { } inline && inline == column.Name)
                    AppendTypeCheck(sql, check);
            }
        }

        // The keys and indexes interleave as declared, which is the sequence
        // their ids are handed out over.
        var sequence = new List<(bool IsIndex, int Position, bool Clustered, int ObjectId)>();
        var keys = 0;
        for (var i = 0; i < type.PendingIndexes.Length; i++)
        {
            while (keys < type.PendingIndexes[i].KeysBefore && keys < type.PendingKeys.Length)
                AddKey(keys++);
            var index = type.PendingIndexes[i];
            sequence.Add((true, i, index.IsClustered, shape.Indexes.First(candidate => candidate.Name == index.Name).ObjectId));
        }
        while (keys < type.PendingKeys.Length)
            AddKey(keys++);
        foreach (var (isIndex, position, _, _) in sequence)
        {
            _ = sql.Append(", ");
            if (isIndex)
                AppendTypeIndex(sql, type.PendingIndexes[position]);
            else
                AppendTypeKey(sql, type, type.PendingKeys[position]);
        }
        foreach (var check in type.PendingChecks)
        {
            if (check.InlineColumn is null)
            {
                _ = sql.Append(", ");
                AppendTypeCheck(sql, check);
            }
        }
        _ = sql.Append(type.IsMemoryOptimized ? ") WITH (MEMORY_OPTIMIZED = ON)" : ")");

        var keyIds = new List<int>();
        var clustered = sequence.FindIndex(static entry => entry.Clustered);
        if (clustered >= 0)
            keyIds.Add(sequence[clustered].ObjectId);
        for (var s = sequence.Count - 1; s >= 0; s--)
        {
            if (s != clustered)
                keyIds.Add(sequence[s].ObjectId);
        }
        return new ReplayStep
        {
            Sql = sql.ToString(),
            SortKey = type.ObjectId,
            ObjectIds = [.. defaultIds, type.ObjectId, .. keyIds, .. shape.CheckConstraints.Select(static check => check.ObjectId)],
            UserTypeIds = [type.UserTypeId],
            CreateDate = type.CreateDate,
            MayDrawMoreIds = true,
        };

        void AddKey(int position)
        {
            var (kind, _, _, clustered, _, _) = type.PendingKeys[position];
            var resolved = shape.KeyConstraints.Items[position];
            sequence.Add((false, position, clustered ?? (kind == KeyConstraintKind.PrimaryKey && !type.PendingIndexes.Any(static index => index.IsClustered)), resolved.ObjectId));
        }
    }

    private static void AppendTypeKey(StringBuilder sql, TableType type, (KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending) key)
    {
        if (key.Name is not null)
            _ = sql.Append("CONSTRAINT ").Append(Quote(key.Name)).Append(' ');
        _ = sql.Append(key.Kind == KeyConstraintKind.PrimaryKey ? "PRIMARY KEY" : "UNIQUE");
        if (key.Clustered is { } clustered)
            _ = sql.Append(clustered ? " CLUSTERED" : " NONCLUSTERED");
        if (key.Options.IsHash)
        {
            _ = sql.Append(" HASH (").Append(ColumnList(type.Columns, key.FullOrdinals)).Append(CultureInfo.InvariantCulture, $") WITH (BUCKET_COUNT = {IndexOptions.BucketCountFor(key.Options)})");
            return;
        }
        _ = sql.Append(" (");
        for (var i = 0; i < key.FullOrdinals.Length; i++)
        {
            if (i > 0)
                _ = sql.Append(", ");
            _ = sql.Append(Quote(type.Columns[key.FullOrdinals[i]].Name)).Append(key.Descending.Length > i && key.Descending[i] ? " DESC" : " ASC");
        }
        _ = sql.Append(')');
        if (key.Options.IgnoreDupKey)
            _ = sql.Append(" WITH (IGNORE_DUP_KEY = ON)");
    }

    private static void AppendTypeIndex(StringBuilder sql, Simulation.PendingInlineIndex index)
    {
        _ = sql.Append("INDEX ").Append(Quote(index.Name));
        if (index.IsUnique)
            _ = sql.Append(" UNIQUE");
        if (index.Options.IsHash)
        {
            _ = sql.Append(" HASH (").Append(string.Join(", ", index.Columns.Select(static column => Quote(column.ColumnName)))).Append(CultureInfo.InvariantCulture, $") WITH (BUCKET_COUNT = {IndexOptions.BucketCountFor(index.Options)})");
            return;
        }
        _ = sql.Append(index.IsClustered ? " CLUSTERED" : " NONCLUSTERED").Append(" (")
            .Append(string.Join(", ", index.Columns.Select(static column => Quote(column.ColumnName) + (column.IsDescending ? " DESC" : " ASC"))))
            .Append(')');
        if (index.IncludeColumnNames.Count != 0)
            _ = sql.Append(" INCLUDE (").Append(string.Join(", ", index.IncludeColumnNames.Select(Quote))).Append(')');
        if (index.FilterDefinition is { } filter)
            _ = sql.Append(" WHERE ").Append(Unwrap(filter));
    }

    private static void AppendTypeCheck(StringBuilder sql, (string? Name, Parser.BooleanExpression Predicate, string? InlineColumn, string Definition, bool NotForReplication) check)
    {
        if (check.Name is not null)
            _ = sql.Append(" CONSTRAINT ").Append(Quote(check.Name));
        _ = sql.Append(" CHECK ");
        if (check.NotForReplication)
            _ = sql.Append("NOT FOR REPLICATION ");
        _ = sql.Append(check.Definition.StartsWith('(') ? check.Definition : $"({check.Definition})");
    }

    private static string KeySql(HeapTable table, KeyConstraint key)
    {
        var sql = new StringBuilder("CONSTRAINT ").Append(Quote(key.Name)).Append(' ')
            .Append(key.Kind == KeyConstraintKind.PrimaryKey ? "PRIMARY KEY" : "UNIQUE")
            .Append(key.IsClustered ? " CLUSTERED (" : key.IsHash ? " NONCLUSTERED HASH (" : " NONCLUSTERED (");
        if (key.IsHash)
            return sql.Append(ColumnList(table.Columns, key.FullOrdinals)).Append(CultureInfo.InvariantCulture, $") WITH (BUCKET_COUNT = {key.BucketCount})").ToString();
        for (var i = 0; i < key.FullOrdinals.Length; i++)
        {
            if (i > 0)
                _ = sql.Append(", ");
            _ = sql.Append(Quote(table.Columns[key.FullOrdinals[i]].Name)).Append(key.IsDescending(i) ? " DESC" : " ASC");
        }
        _ = sql.Append(')');
        if (key.IgnoreDupKey)
            _ = sql.Append(" WITH (IGNORE_DUP_KEY = ON)");
        return sql.ToString();
    }

    /// <summary>A memory-optimized table's index as its <c>CREATE TABLE</c> declares it.</summary>
    private static string InlineIndexSql(HeapTable table, Index index)
    {
        var sql = new StringBuilder("INDEX ").Append(Quote(index.Name));
        return index switch
        {
            { IsColumnstore: true } => sql.Append(" CLUSTERED COLUMNSTORE").ToString(),
            { IsHash: true } => sql.Append(" HASH (").Append(ColumnList(table.Columns, index.KeyFullOrdinals)).Append(CultureInfo.InvariantCulture, $") WITH (BUCKET_COUNT = {index.BucketCount})").ToString(),
            _ => sql.Append(index.IsUnique ? " UNIQUE" : "").Append(" NONCLUSTERED (")
                .Append(string.Join(", ", index.KeyColumns.Select(key => Quote(table.Columns[key.ColumnOrdinal].Name) + (key.IsDescending ? " DESC" : " ASC")))).Append(')').ToString(),
        };
    }

    private static ReplayStep SecurityPolicyStep(Database database, Schema schema, SecurityPolicy policy)
    {
        var state = policy.State;
        var sql = new StringBuilder("CREATE SECURITY POLICY ").Append(Qualified(schema, policy.Name));
        for (var i = 0; i < state.Predicates.Length; i++)
        {
            var predicate = state.Predicates[i];
            var target = database.Schemas.Select(static pair => pair.Value).First(candidate => candidate.SchemaId == predicate.Target.SchemaId);
            _ = sql.Append(i == 0 ? " ADD " : ", ADD ").Append(predicate.Kind == SecurityPredicateKind.Filter ? "FILTER" : "BLOCK").Append(" PREDICATE ").Append(Unwrap(predicate.Definition))
                .Append(" ON ").Append(Qualified(target, predicate.Target.Name)).Append(predicate.Operation switch
                {
                    BlockOperation.AfterInsert => " AFTER INSERT",
                    BlockOperation.AfterUpdate => " AFTER UPDATE",
                    BlockOperation.BeforeDelete => " BEFORE DELETE",
                    BlockOperation.BeforeUpdate => " BEFORE UPDATE",
                    _ => "",
                });
        }
        _ = sql.Append(" WITH (STATE = ").Append(state.IsEnabled ? "ON" : "OFF").Append(", SCHEMABINDING = ").Append(state.IsSchemaBound ? "ON)" : "OFF)")
            .Append(state.NotForReplication ? " NOT FOR REPLICATION" : "");
        return new ReplayStep { Sql = sql.ToString(), SortKey = policy.ObjectId, ObjectIds = [policy.ObjectId], CreateDate = policy.CreateDate };
    }

    private static string CheckDefinition(CheckConstraint check) =>
        check.Definition is { } definition
            ? definition.StartsWith('(') ? definition : $"({definition})"
            : throw new NotSupportedException($"BACKUP DATABASE of the CHECK constraint '{check.Name}', which has no captured definition, isn't modeled by the simulator.");

    /// <summary>A column's definition as <c>CREATE TABLE</c> takes it, without its constraints.</summary>
    private static void AppendColumn(StringBuilder sql, HeapColumn column, Database database)
    {
        _ = sql.Append(Quote(column.Name)).Append(' ');
        // A column set computes from the sparse columns but is declared by its
        // type alone, below.
        if (column.Computed is not null && !column.IsColumnSet)
        {
            _ = sql.Append("AS ").Append(column.ComputedDefinition ?? throw new NotSupportedException(
                $"BACKUP DATABASE of the computed column '{column.Name}', which has no captured definition, isn't modeled by the simulator."));
            if (column.IsPersisted)
                _ = sql.Append(column.Nullable ? " PERSISTED" : " PERSISTED NOT NULL");
            return;
        }
        if (column.AliasType is { } alias)
        {
            _ = sql.Append(Qualified(alias.Schema, alias.Name));
        }
        else if (column.XmlSchemaCollection is { } collection)
        {
            var collectionSchema = database.Schemas.Select(static pair => pair.Value).First(candidate => candidate.SchemaId == collection.SchemaId);
            _ = sql.Append("xml(").Append(column.XmlDocument ? "DOCUMENT " : "CONTENT ").Append(Qualified(collectionSchema, collection.Name)).Append(')');
        }
        else
        {
            _ = sql.Append(TypeSql(column.PlainType, column.SpelledNumeric));
        }
        if (column.IsColumnSet)
        {
            _ = sql.Append(" COLUMN_SET FOR ALL_SPARSE_COLUMNS");
            return;
        }
        if (column.Collation is { } collation)
            _ = sql.Append(" COLLATE ").Append(collation);
        if (column.MaskingFunction is { } mask)
            _ = sql.Append(" MASKED WITH (FUNCTION = '").Append(mask.Definition.Replace("'", "''", StringComparison.Ordinal)).Append("')");
        if (column.GeneratedAs != GeneratedAlwaysAsRow.None)
            _ = sql.Append(column.GeneratedAs == GeneratedAlwaysAsRow.Start ? " GENERATED ALWAYS AS ROW START" : " GENERATED ALWAYS AS ROW END").Append(column.IsHidden ? " HIDDEN" : "");
        if (column.Identity is { } identity)
        {
            _ = sql.Append(" IDENTITY(").Append(identity.Seed.ToString(CultureInfo.InvariantCulture)).Append(", ")
                .Append(identity.Increment.ToString(CultureInfo.InvariantCulture)).Append(')');
            if (identity.NotForReplication)
                _ = sql.Append(" NOT FOR REPLICATION");
        }
        if (column.IsRowGuidCol)
            _ = sql.Append(" ROWGUIDCOL");
        if (column.IsSparse)
            _ = sql.Append(" SPARSE");
        if (column.Type is EncryptedSqlType encrypted)
        {
            _ = sql.Append(" ENCRYPTED WITH (COLUMN_ENCRYPTION_KEY = ").Append(Quote(encrypted.Key.Name))
                .Append(", ENCRYPTION_TYPE = ").Append(encrypted.EncryptionTypeName)
                .Append(", ALGORITHM = '").Append(EncryptedSqlType.AlgorithmName).Append("')");
        }
        _ = sql.Append(column.Nullable ? " NULL" : " NOT NULL");
    }

    /// <summary>A built-in type as a declaration writes it.</summary>
    private static string TypeSql(SqlType type, bool spelledNumeric) => type switch
    {
        DecimalSqlType d => string.Create(CultureInfo.InvariantCulture, $"{(spelledNumeric ? "numeric" : "decimal")}({d.precision}, {d.scale})"),
        _ => type.ToString()!,
    };

    private static string ActionSql(ReferentialAction action) => action switch
    {
        ReferentialAction.Cascade => "CASCADE",
        ReferentialAction.SetDefault => "SET DEFAULT",
        ReferentialAction.SetNull => "SET NULL",
        _ => "NO ACTION",
    };

    private static string ColumnList(HeapColumn[] columns, int[] ordinals) => string.Join(", ", ordinals.Select(ordinal => Quote(columns[ordinal].Name)));

    /// <summary>A filter definition without the one paren pair the catalog wraps it in.</summary>
    private static string Unwrap(string definition)
    {
        if (definition.Length < 2 || definition[0] != '(' || definition[^1] != ')')
            return definition;
        var depth = 0;
        var quoted = '\0';
        for (var i = 0; i < definition.Length; i++)
        {
            var c = definition[i];
            if (quoted != '\0')
            {
                if (c == quoted)
                    quoted = '\0';
                continue;
            }
            switch (c)
            {
                case '\'':
                    quoted = '\'';
                    break;
                case '[':
                    quoted = ']';
                    break;
                case '(':
                    depth++;
                    break;
                case ')':
                    if (--depth == 0 && i != definition.Length - 1)
                        return definition;
                    break;
            }
        }
        return definition[1..^1];
    }

    internal static string Quote(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    private static string Qualified(Schema schema, string name) => $"{Quote(schema.Name)}.{Quote(name)}";
}
