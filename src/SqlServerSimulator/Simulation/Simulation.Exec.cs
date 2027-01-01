using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// The kind real names in Msg 2809 for an <c>EXEC</c> whose name the
    /// caller's search finds an object of another kind under, or null for none
    /// (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    private static string? NonProcedureKind(BatchContext batch, MultiPartName name)
    {
        if (!batch.TryResolveCallerSchema(name, out var schema))
            return null;
        var leaf = name.Leaf;
        return schema.HeapTables.ContainsKey(leaf) ? "table"
            : schema.Views.ContainsKey(leaf) ? "view"
            : schema.Sequences.ContainsKey(leaf) ? "sequence"
            : schema.Triggers.ContainsKey(leaf) ? "trigger"
            : schema.Rules.ContainsKey(leaf) ? "rule"
            : schema.Defaults.ContainsKey(leaf) ? "default"
            : schema.HasConstraintNamed(leaf) ? "constraint"
            : null;
    }

    /// <summary>
    /// Whether a system procedure opens the <c>IMPLICIT_TRANSACTIONS</c>
    /// transaction as it starts: those real writes in T-SQL over the catalog
    /// do, their first query opening it — the <c>sp_help</c> family, the ODBC
    /// catalog set, <c>sp_rename</c>, the extended-property and bind
    /// procedures — while the ones below run no query of their own, and
    /// <c>sp_executesql</c> leaves it to the statements it runs (probed
    /// 2026-09-28 against SQL Server 2025). The legacy security procedures
    /// that wrap their work in a transaction of their own check
    /// <c>@@TRANCOUNT</c> before any query, so that transaction is the one
    /// they open, and commit (probed 2026-10-17). A call whose arguments don't
    /// bind (Msg 201) never starts, so it takes the transaction back.
    /// </summary>
    private static bool OpensImplicitTransaction(string systemProcName) => systemProcName is not (
        "sp_addlinkedserver" or "sp_addlinkedsrvlogin" or "sp_addrolemember" or "sp_addumpdevice" or "sp_cursor" or "sp_cursorclose" or "sp_cursorexecute" or "sp_cursorfetch" or "sp_cursoropen" or "sp_cursoroption" or "sp_cursorprepare" or "sp_cursorprepexec" or "sp_cursorunprepare" or "sp_dropdevice" or "sp_execute" or "sp_prepare" or "sp_prepexec" or "sp_procoption" or "sp_unprepare" or "sp_describe_first_result_set"
        or "sp_describe_parameter_encryption" or "sp_describe_undeclared_parameters" or "sp_droplinkedsrvlogin" or "sp_droprolemember" or "sp_dropserver"
        or "sp_executesql" or "sp_getapplock" or "sp_releaseapplock" or "sp_sequence_get_range" or "sp_server_diagnostics" or "sp_serveroption" or "sp_set_session_context"
        or "sp_setapprole" or "sp_tableoption" or "sp_unsetapprole" or "sp_xml_preparedocument" or "sp_xml_removedocument"
        or "sp_cycle_errorlog" or "sp_enumerrorlogs" or "sp_readerrorlog" or "xp_enumerrorlogs" or "xp_logevent" or "xp_readerrorlog"
        or "sp_trace_create" or "sp_trace_generateevent" or "sp_trace_setevent" or "sp_trace_setfilter" or "sp_trace_setstatus" or "sp_audit_write"
        or "xp_cmdshell" or "xp_getnetname" or "xp_instance_regread" or "xp_msver" or "xp_qv" or "xp_regread"
        or "xp_regenumvalues" or "xp_instance_regenumvalues" or "xp_regenumkeys" or "xp_instance_regenumkeys"
        or "xp_sysmail_activate" or "xp_sysmail_attachment_load" or "xp_sysmail_format_query"
        or "xp_create_subdir" or "xp_delete_file" or "xp_delete_files" or "xp_dirtree" or "xp_fileexist"
        or "xp_fixeddrives" or "xp_loginconfig" or "xp_servicecontrol" or "sp_flush_log"
        or "sp_addapprole" or "sp_addlogin" or "sp_addrole" or "sp_addsrvrolemember" or "sp_adduser" or "sp_approlepassword" or "sp_defaultdb" or "sp_defaultlanguage"
        or "sp_dropapprole" or "sp_droplogin" or "sp_droprole" or "sp_dropsrvrolemember" or "sp_grantdbaccess" or "sp_password" or "sp_revokedbaccess"
        or "sp_denylogin" or "sp_grantlogin" or "sp_revokelogin")
        && !systemProcName.StartsWith("sp_OA", StringComparison.Ordinal);

    /// <summary>
    /// Whether a system procedure only reads, so running it leaves the cached
    /// catalog rows (<see cref="CatalogRows"/>) valid. Every other one — the
    /// binders, the extended-property and trigger-order procedures,
    /// <c>sp_refreshview</c>, and whatever joins them later — invalidates the
    /// cache when it finishes. <c>sp_executesql</c> and the
    /// <c>sp_MSforeach*</c> pair run ordinary statements, each of which
    /// invalidates for itself.
    /// </summary>
    private static bool LeavesCatalogUnchanged(string systemProcName) => systemProcName is
        "sp_bindsession" or "sp_column_privileges" or "sp_columns" or "sp_cursor" or "sp_cursorclose" or "sp_cursorexecute" or "sp_cursorfetch" or "sp_cursoropen" or "sp_cursoroption" or "sp_cursorprepare" or "sp_cursorprepexec" or "sp_cursorunprepare" or "sp_columns_90" or "sp_columns_100" or "sp_columns_170" or "sp_databases" or "sp_datatype_info" or "sp_datatype_info_90" or "sp_datatype_info_170" or "sp_dbfixedrolepermission"
        or "sp_datatype_info_100" or "sp_depends" or "sp_describe_first_result_set" or "sp_describe_parameter_encryption" or "sp_describe_undeclared_parameters"
        or "sp_estimate_data_compression_savings" or "sp_execute" or "sp_executesql" or "sp_fkeys" or "sp_fulltext_load_thesaurus_file" or "sp_getapplock" or "sp_help" or "sp_help_fulltext_catalogs"
        or "sp_help_fulltext_columns" or "sp_help_fulltext_system_components" or "sp_help_fulltext_tables" or "sp_helpconstraint" or "sp_helpdb"
        or "sp_getbindtoken" or "sp_helpdbfixedrole" or "sp_helpdevice" or "sp_helpfilegroup" or "sp_helpntgroup" or "sp_helprole"
        or "sp_helpextendedproc" or "sp_helplogins"
        or "sp_helpfile" or "sp_helpindex" or "sp_helprotect" or "sp_helpsrvrole" or "sp_helpsrvrolemember" or "sp_helpstats" or "sp_helptext" or "sp_helptrigger"
        or "sp_helpuser" or "sp_MSforeachdb" or "sp_MSforeachtable" or "sp_pkeys" or "sp_query_store_clear_hints"
        or "sp_query_store_clear_message_queues" or "sp_query_store_consistency_check" or "sp_query_store_flush_db" or "sp_query_store_force_plan"
        or "sp_query_store_remove_plan" or "sp_query_store_remove_plan_feedback" or "sp_query_store_remove_query" or "sp_query_store_reset_exec_stats"
        or "sp_prepare" or "sp_prepexec" or "sp_query_store_set_hints" or "sp_query_store_unforce_plan" or "sp_releaseapplock"
        or "sp_server_diagnostics" or "sp_server_info" or "sp_set_session_context" or "sp_spaceused" or "sp_special_columns"
        or "sp_special_columns_90" or "sp_special_columns_100" or "sp_sproc_columns" or "sp_sproc_columns_90" or "sp_sproc_columns_100" or "sp_statistics"
        or "sp_statistics_100" or "sp_stored_procedures" or "sp_table_privileges" or "sp_table_type_columns_100" or "sp_table_type_pkeys" or "sp_table_types" or "sp_tablecollations" or "sp_tablecollations_90" or "sp_tablecollations_100"
        or "sp_tables" or "sp_procedure_params_100_managed" or "sp_procedure_params_managed" or "sp_columns_managed" or "sp_indexes_managed" or "sp_indexcolumns_managed"
        or "sp_unprepare" or "xp_fixeddrives" or "xp_loginconfig" or "xp_servicecontrol" or "sp_srvrolepermission" or "sp_flush_log"
        or "sp_MStablespace" or "sp_MSindexspace" or "sp_MShelpindex" or "sp_MShelptype" or "sp_MShelpcolumns" or "sp_MSdependencies"
        or "sp_resetstatus" or "sp_clean_db_free_space" or "sp_clean_db_file_free_space" or "sp_validname" or "sp_who" or "sp_who2" or "sp_xml_preparedocument" or "sp_xml_removedocument"
        or "xp_cmdshell" or "xp_getnetname" or "xp_instance_regread" or "xp_logininfo" or "xp_msver" or "xp_qv" or "xp_regread"
        or "xp_regenumvalues" or "xp_instance_regenumvalues" or "xp_regenumkeys" or "xp_instance_regenumkeys"
        or "xp_sysmail_activate" or "xp_sysmail_attachment_load" or "xp_sysmail_format_query"
        or "xp_create_subdir" or "xp_delete_file" or "xp_delete_files" or "xp_dirtree" or "xp_fileexist"
        or "sp_cycle_errorlog" or "sp_enumerrorlogs" or "sp_readerrorlog" or "xp_enumerrorlogs" or "xp_logevent" or "xp_readerrorlog"
        or "sp_trace_create" or "sp_trace_generateevent" or "sp_trace_setevent" or "sp_trace_setfilter" or "sp_trace_setstatus" or "sp_audit_write"
        || systemProcName.StartsWith("sp_OA", StringComparison.Ordinal)
        || IsOleDbRowsetProcedure(systemProcName);

    /// <summary>
    /// <c>EXEC @v</c>: the procedure named by a character-string variable,
    /// parsed the way a written name is and reported as the string spells it —
    /// probe-confirmed against SQL Server 2025 (2026-09-23), system procedures
    /// included. A variable of another type is Msg 8199 even in a branch that
    /// doesn't run; a NULL is Msg 2812 for <c>''</c> and an unparsable value
    /// Msg 203.
    /// </summary>
    private static MultiPartName ProcedureNameFromVariable(BatchContext batch, string variableName)
    {
        var slot = batch.GetVariableSlot(variableName);
        if (slot.DeclaredType is not (CharSqlType or VarcharSqlType or NCharSqlType or NVarcharSqlType or SystemNameSqlType))
            throw SimulatedSqlException.ExecuteProcedureNameNotString();
        if (batch.IsSkipping)
            return new MultiPartName("");
        if (slot.Value.IsNull)
            throw SimulatedSqlException.CouldNotFindStoredProcedure("");
        var text = slot.Value.AsString;
        return Parser.Expressions.ObjectId.TryParseObjectName(text, out var parsed)
            ? parsed
            : throw SimulatedSqlException.NotAValidIdentifier(text);
    }

    /// <summary>
    /// Matches <paramref name="leaf"/> against the system procedure names
    /// under the database collation's equality, returning the canonical
    /// as-declared name (so the dispatch switch in <see cref="ParseExec"/>
    /// can match ordinal string constants) or null when the name is not a
    /// system procedure. Matching is collation-aware — probe-confirmed
    /// (2026-05-21): system proc names follow the database collation, so
    /// <c>SP_EXECUTESQL</c> on a case-sensitive database misses here and
    /// falls through to "procedure not found".
    /// </summary>
    private static string? ResolveSystemProcedureName(Collation collation, string leaf)
    {
        // Lazily built once per interned collation instance (stable across
        // ALTER DATABASE COLLATE, which swaps the database's field to a
        // different interned instance). A concurrent first-touch race is
        // benign: both threads build identical sets and the reference
        // assignment is atomic.
        // Canonical list + per-proc rationale live on BuiltInResources.SystemProcedureNames
        // (shared with the sys.system_objects projection). Each xp_/sp_ leaf
        // routes here from any current database (real SQL Server resolves
        // sp_/xp_ system procs through master).
        var lookup = collation.SystemProcedureLookup ??= new HashSet<string>(BuiltInResources.SystemProcedureNames, collation);
        return lookup.TryGetValue(leaf, out var canonical) ? canonical : null;
    }

    /// <summary>
    /// Parses an <c>[@rc =] EXEC[UTE] target [args]</c> statement where
    /// <c>target</c> is either a procedure name (regular EXEC), a
    /// parenthesized dynamic-SQL operand (<c>EXEC ('<i>sql</i>')</c>), or
    /// the special <c>sp_executesql</c> shape. Yields the invoked code's
    /// result sets (procedure body SELECTs / dynamic-SQL statements) to the
    /// outer caller's iterator. Probed against SQL Server 2025 (2026-05-12).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Argument grammar (per <see cref="ParseExecArgument"/>): each EXEC
    /// argument is either a literal, an <c>@variable</c> reference (with an
    /// optional <c>OUTPUT</c>/<c>OUT</c> suffix), or the <c>DEFAULT</c>
    /// keyword. Arithmetic expressions in argument position are NOT
    /// accepted — probe-confirmed: <c>EXEC p @x - 1</c> raises Msg 102 in
    /// real SQL Server.
    /// </para>
    /// <para>
    /// Positional and named args can mix only with named coming AFTER
    /// positional. Once a <c>@name = value</c> appears, every subsequent
    /// arg must also be in that form (Msg 119 verbatim wording probe-
    /// confirmed). Within named args, no duplicates (Msg 8143) and no
    /// unknown parameter names (Msg 201).
    /// </para>
    /// </remarks>
    private IEnumerable<SimulatedStatementOutcome> ParseExec(BatchContext batch, bool implicitExec = false, bool insertExecSource = false, bool settledUnderFmtOnly = false)
    {
        var context = batch.Parser;
        var callStart = context.SaveCheckpoint();

        // Optional `@rc = ` return-code capture between EXEC and the proc
        // name. Only the explicit-EXEC form carries it — the bare implicit-EXEC
        // form (a batch's first statement being just `proc [args]`) has no
        // leading keyword and no return-code capture.
        string? returnCodeVar = null;
        if (!implicitExec)
        {
            context.MoveNextRequired(); // consume EXEC / EXECUTE

            // EXECUTE AS { LOGIN | USER } = 'name' collides with proc invocation at
            // the EXEC keyword; the AS keyword after EXECUTE disambiguates. It
            // yields no result sets.
            if (context.Token is ReservedKeyword { Keyword: Keyword.As })
            {
                ExecuteAsStatement(batch);
                yield break;
            }

            // The grammar is `EXEC [@rc = ] proc_name [args]` — probe-confirmed
            // against SQL Server 2025. Peek for `@var =` and consume both tokens
            // when present; the dynamic-SQL form `EXEC (@sql)` doesn't accept a
            // return-code variable (Msg 102 on its `(`, probed 2026-09-24).
            if (context.Token is AtPrefixedString rcCandidate)
            {
                var checkpoint = context.SaveCheckpoint();
                context.MoveNextOptional();
                if (context.Token is Operator { Character: '=' })
                {
                    returnCodeVar = rcCandidate.Value;
                    context.MoveNextRequired();
                    if (batch.IsSkipping && !batch.Variables.ContainsKey(returnCodeVar) && context.Token is Name or AtPrefixedString)
                        throw SimulatedSqlException.MustDeclareScalarVariable(returnCodeVar);
                }
                else
                {
                    context.RestoreCheckpoint(checkpoint);
                }
            }

            // EXEC OPENDATASOURCE(…).db.schema.proc meets what every
            // OPENDATASOURCE does as the batch compiles.
            if (context.Token is ReservedKeyword { Keyword: Keyword.OpenDataSource })
                throw Selection.ParseOpenDataSource(context);

            // EXEC (<string-expr>) — dynamic-SQL form. The expression's value
            // is re-tokenized as a fresh batch inside its own child
            // BatchContext (so outer @vars aren't visible, matching probed
            // behavior).
            if (context.Token is Operator { Character: '(' })
            {
                if (returnCodeVar is not null)
                    throw SimulatedSqlException.SyntaxErrorNear(context);

                // Real refuses the string form inside a function (Msg 443
                // 'EXECUTE STRING') while leaving `EXEC <proc>` and
                // `EXEC sp_executesql` creatable — probe-confirmed.
                FunctionBodyShape.NoteSideEffect(batch, "EXECUTE STRING", FunctionBodyShape.ControlOperatorState);
                foreach (var outcome in ParseExecDynamicSql(batch, insertExecSource))
                    yield return outcome;
                yield break;
            }
        }

        MultiPartName procName;
        var namedByVariable = context.Token is AtPrefixedString;
        if (context.Token is AtPrefixedString nameVariable)
        {
            procName = batch.WithoutLocalServer(ProcedureNameFromVariable(batch, nameVariable.Value), called: true);
        }
        else
        {
            // A leading `.` opens a name whose db/schema positions are omitted
            // (`..sp_tablecollations_100`, the form SqlClient's SqlBulkCopy sends);
            // ParseObjectName consumes the empty leading segments.
            if (context.Token is not Name and not Operator { Character: '.' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            // A temporary procedure's database part is ignored with Msg 2701,
            // and its server part dropped, as a temporary table's are (probed
            // 2026-10-16 against SQL Server 2025).
            procName = batch.WithoutLocalServer(BatchContext.TemporaryTableName(context, BatchContext.ParseObjectName(context)), called: true);
        }
        context.MoveNextOptional();

        // `EXEC p;2` runs number 2 of the procedure group p; a statement can't
        // open with a number, so a `;` before one is never a separator.
        short groupNumber = 1;
        if (context.Token is Operator { Character: ';' })
        {
            var beforeNumber = context.SaveCheckpoint();
            if (context.GetNextOptional() is Numeric number
                && short.TryParse(context.Command.SentText.AsSpan(number.StartIndex, number.EndIndex - number.StartIndex), out groupNumber)
                && groupNumber >= 1)
            {
                context.MoveNextOptional();
            }
            else
            {
                groupNumber = 1;
                context.RestoreCheckpoint(beforeNumber);
            }
        }

        // A four-part name calls a linked server's procedure, and a synonym's
        // base of the sys schema a system one.
        var called = batch.ExpandSynonym(procName);
        if (BuiltInToken.Equals(called.ImmediateQualifier ?? "", "sys") && batch.TryResolveSynonym(procName, out _))
            procName = called;
        if (called is { Count: 4 } remoteProcedure)
        {
            var remoteArguments = ParseExecArguments(context, batch);
            var remoteResultSets = ParseExecuteOptions(batch, insertExecSource);
            if (batch.IsSkipping)
                yield break;
            var remoteCall = InvokeRemoteProcedure(batch, remoteProcedure, remoteArguments, returnCodeVar, insertExecSource);
            foreach (var outcome in remoteResultSets?.Shapes is not { } remoteShapes ? remoteCall : ApplyResultSetsContract(remoteCall, new ResultSetsSink(remoteShapes, outer: null)))
                yield return outcome;
            batch.CurrentStatement.SuppressErrorReset = true;
            yield break;
        }

        if (!batch.IsSkipping)
            RequireCalledDatabase(batch, called);

        // System procedures route to built-in handlers before generic
        // resolution. ResolveSystemProcedureName does the collation-aware
        // match and hands back the canonical as-declared name, so the
        // switch arms below match ordinary string constants regardless of
        // the SQL text's casing. A null falls through to user-procedure
        // resolution.
        var systemProcName = ResolveSystemProcedureName(batch.CurrentDatabase.Collation, procName.Leaf) ?? ResolveAgentProcedureName(batch, procName);
        if (systemProcName is not null && !BatchContext.IsSystemSpelling(batch.CurrentDatabase, procName, procName.Leaf))
            systemProcName = null;
        if (systemProcName is not (null or "sp_executesql" or "sp_execute" or "sp_prepexec") && batch.Connection.FmtOnly && !batch.IsSkipping && !settledUnderFmtOnly)
        {
            context.RestoreCheckpoint(callStart);
            foreach (var outcome in this.CallSystemProcedureUnderFmtOnly(batch, systemProcName, implicitExec, insertExecSource))
                yield return outcome;
            yield break;
        }
        // The procedures that change an object's definition and nothing else
        // refuse a doomed transaction as DDL does (probed 2026-12-29 against
        // SQL Server 2025); the rest that write do so themselves.
        if (systemProcName is "sp_bindefault" or "sp_bindrule" or "sp_changeobjectowner" or "sp_indexoption" or "sp_recompile" or "sp_settriggerorder" or "sp_tableoption" or "sp_unbindefault" or "sp_unbindrule"
            && !batch.IsSkipping)
        {
            RejectWriteInDoomedTransaction(batch.Connection);
        }
        var calledAs = procName.WithoutOmittedLeading().Written;
        var systemProc = systemProcName switch
        {
            null => null,
            "sp_add_trusted_assembly" => InvokeSpAddTrustedAssembly(batch),
            "sp_addextendedproperty" => InvokeSpExtendedProperty(batch, ExtendedPropertyOp.Add),
            "sp_addlinkedserver" => InvokeSpAddLinkedServer(batch),
            "sp_addlogin" => this.InvokeSpAddLogin(batch, calledAs),
            "sp_addlinkedsrvlogin" => InvokeSpAddLinkedSrvLogin(batch, calledAs),
            "sp_addmessage" => InvokeSpAddMessage(batch, calledAs),
            "sp_addapprole" => this.InvokeSpAddAppRole(batch, calledAs),
            "sp_addrole" => this.InvokeSpAddRole(batch, calledAs),
            "sp_approlepassword" => this.InvokeSpAppRolePassword(batch, calledAs),
            "sp_db_vardecimal_storage_format" => this.InvokeSpDbVardecimalStorageFormat(batch, calledAs, returnCodeVar),
            "sp_dbcmptlevel" => this.InvokeSpDbCmptLevel(batch, calledAs, returnCodeVar),
            "sp_addumpdevice" => this.InvokeSpAddUmpDevice(batch, calledAs),
            "sp_dropdevice" => this.InvokeSpDropDevice(batch, calledAs),
            "sp_changeobjectowner" => this.InvokeSpChangeObjectOwner(batch, calledAs),
            "sp_procoption" => this.InvokeSpProcOption(batch, calledAs),
            "sp_prepare" => this.InvokeSpPrepare(batch),
            "sp_execute" => this.InvokeSpExecute(batch, returnCodeVar, insertExecSource),
            "sp_prepexec" => this.InvokeSpPrepExec(batch, returnCodeVar, insertExecSource),
            "sp_unprepare" => InvokeSpUnprepare(batch),
            "sp_cursor" => ApiCursorCall(this.InvokeSpCursor(batch)),
            "sp_cursorclose" => ApiCursorCall(InvokeSpCursorClose(batch)),
            "sp_cursorexecute" => ApiCursorCall(this.InvokeSpCursorExecute(batch)),
            "sp_cursorfetch" => ApiCursorCall(InvokeSpCursorFetch(batch, returnCodeVar)),
            "sp_cursoropen" => ApiCursorCall(this.InvokeSpCursorOpen(batch)),
            "sp_cursoroption" => ApiCursorCall(InvokeSpCursorOption(batch)),
            "sp_cursorprepare" => ApiCursorCall(this.InvokeSpCursorPrepare(batch)),
            "sp_cursorprepexec" => ApiCursorCall(this.InvokeSpCursorPrepExec(batch)),
            "sp_cursorunprepare" => ApiCursorCall(InvokeSpCursorUnprepare(batch)),
            "sp_estimate_data_compression_savings" => InvokeSpEstimateDataCompressionSavings(batch, calledAs),
            "sp_create_plan_guide" => this.InvokeSpCreatePlanGuide(batch, calledAs),
            "sp_control_plan_guide" => InvokeSpControlPlanGuide(batch, calledAs),
            "sp_get_query_template" => this.InvokeSpGetQueryTemplate(batch, calledAs, returnCodeVar),
            "sp_dropapprole" => this.InvokeSpDropAppRole(batch, calledAs),
            "sp_renamedb" => InvokeSpRenameDb(batch, calledAs),
            "sp_addrolemember" => InvokeSpRoleMember(batch, isAdd: true),
            "sp_addsrvrolemember" => this.InvokeSpAddSrvRoleMember(batch, calledAs),
            "sp_adduser" => this.InvokeSpAddUser(batch, calledAs),
            "sp_change_users_login" => Uncounted(this.InvokeSpChangeUsersLogin(batch, calledAs)),
            "sp_addtype" => this.InvokeSpAddType(batch, calledAs),
            "sp_autostats" => InvokeSpAutoStats(batch, calledAs),
            "sp_bindsession" => InvokeSpBindSession(batch),
            "sp_createstats" => this.InvokeSpCreateStats(batch, calledAs),
            "sp_indexoption" => this.InvokeSpIndexOption(batch, calledAs),
            "sp_tableoption" => InvokeSpTableOption(batch, calledAs),
            "sp_updatestats" => InvokeSpUpdateStats(batch, calledAs),
            "sp_altermessage" => InvokeSpAlterMessage(batch, calledAs),
            "sp_bindefault" => InvokeSpBind(batch, CalledName(procName), isRule: false),
            "sp_bindrule" => InvokeSpBind(batch, CalledName(procName), isRule: true),
            "sp_changedbowner" => InvokeSpChangeDbOwner(batch),
            "sp_column_privileges" => InvokeSpColumnPrivileges(batch),
            "sp_columns" => InvokeSpColumns(batch, systemProcName, SpColumnsVersion.Classic),
            "sp_columns_90" => InvokeSpColumns(batch, systemProcName, SpColumnsVersion.V90),
            "sp_columns_100" => InvokeSpColumns(batch, systemProcName, SpColumnsVersion.V100),
            "sp_columns_170" => InvokeSpColumns(batch, systemProcName, SpColumnsVersion.V170),
            "sp_clean_db_file_free_space" => InvokeSpCleanDbFreeSpace(batch, systemProcName, calledAs, oneFile: true),
            "sp_clean_db_free_space" => InvokeSpCleanDbFreeSpace(batch, systemProcName, calledAs, oneFile: false),
            "sp_flush_log" => InvokeSpFlushLog(batch, returnCodeVar),
            "sp_resetstatus" => InvokeSpResetStatus(batch, systemProcName, calledAs, returnCodeVar),
            "sp_attach_db" or "sp_attach_single_file_db" => this.InvokeSpAttachDb(batch, systemProcName, calledAs),
            "sp_detach_db" => this.InvokeSpDetachDb(batch, calledAs, returnCodeVar),
            "sp_sqlexec" => this.InvokeSpSqlExec(batch, systemProcName, calledAs, returnCodeVar),
            "sp_srvrolepermission" => InvokeSpSrvRolePermission(batch, systemProcName, calledAs),
            "xp_fixeddrives" => InvokeXpFixedDrives(batch),
            "xp_loginconfig" => InvokeXpLoginConfig(batch, calledAs, returnCodeVar),
            "xp_servicecontrol" => InvokeXpServiceControl(batch, calledAs),
            "sp_columns_managed" => InvokeSpColumnsManaged(batch, systemProcName, calledAs),
            "sp_indexcolumns_managed" => InvokeSpIndexesManaged(batch, systemProcName, calledAs, columns: true),
            "sp_indexes_managed" => InvokeSpIndexesManaged(batch, systemProcName, calledAs, columns: false),
            "sp_procedure_params_100_managed" => InvokeSpProcedureParamsManaged(batch, systemProcName, calledAs, v100: true),
            "sp_procedure_params_managed" => InvokeSpProcedureParamsManaged(batch, systemProcName, calledAs, v100: false),
            "sp_configure" => Uncounted(InvokeSpConfigure(batch, CalledName(procName))),
            "sp_datatype_info" => InvokeSpDatatypeInfo(batch, systemProcName, SpColumnsVersion.Classic),
            "sp_datatype_info_90" => InvokeSpDatatypeInfo(batch, systemProcName, SpColumnsVersion.V90),
            "sp_datatype_info_100" => InvokeSpDatatypeInfo(batch, systemProcName, SpColumnsVersion.V100),
            "sp_datatype_info_170" => InvokeSpDatatypeInfo(batch, systemProcName, SpColumnsVersion.V170),
            "sp_databases" => Uncounted(InvokeSpDatabases(batch)),
            "sp_cursor_list" => InvokeSpCursorList(batch, CalledName(procName)),
            "sp_dbfixedrolepermission" => InvokeSpDbFixedRolePermission(batch),
            "sp_depends" => InvokeSpDepends(batch, CalledName(procName)),
            "sp_describe_cursor" => InvokeSpDescribeCursor(batch, CalledName(procName), CursorDescription.Cursor),
            "sp_describe_cursor_columns" => InvokeSpDescribeCursor(batch, CalledName(procName), CursorDescription.Columns),
            "sp_describe_cursor_tables" => InvokeSpDescribeCursor(batch, CalledName(procName), CursorDescription.Tables),
            "sp_describe_first_result_set" => this.InvokeSpDescribeFirstResultSet(batch),
            "sp_describe_parameter_encryption" => this.InvokeSpDescribeParameterEncryption(batch),
            "sp_describe_undeclared_parameters" => this.InvokeSpDescribeUndeclaredParameters(batch),
            "sp_defaultdb" => this.InvokeSpDefaultDb(batch, calledAs),
            "sp_defaultlanguage" => this.InvokeSpDefaultLanguage(batch, calledAs),
            "sp_drop_trusted_assembly" => InvokeSpDropTrustedAssembly(batch),
            "sp_dropextendedproperty" => InvokeSpExtendedProperty(batch, ExtendedPropertyOp.Drop),
            "sp_droplogin" => this.InvokeSpDropLogin(batch, calledAs),
            "sp_dropmessage" => InvokeSpDropMessage(batch, calledAs),
            "sp_droprole" => this.InvokeSpDropRole(batch, calledAs),
            "sp_droprolemember" => InvokeSpRoleMember(batch, isAdd: false),
            "sp_dropsrvrolemember" => this.InvokeSpDropSrvRoleMember(batch, calledAs),
            "sp_dropuser" => this.InvokeSpDropUser(batch, calledAs),
            "sp_grantdbaccess" => this.InvokeSpGrantDbAccess(batch, calledAs),
            "sp_helplanguage" => InvokeSpHelpLanguage(batch, calledAs),
            "sp_helpserver" => Uncounted(InvokeSpHelpServer(batch, calledAs)),
            "sp_linkedservers" => InvokeSpLinkedServers(batch, calledAs),
            "sp_testlinkedserver" => InvokeSpTestLinkedServer(batch, calledAs),
            "sp_catalogs" => InvokeSpCatalogs(batch, calledAs),
            "sp_tables_ex" => InvokeSpTablesEx(batch, calledAs),
            "sp_columns_ex" => InvokeSpColumnsEx(batch, calledAs),
            "sp_foreignkeys" => InvokeSpForeignKeys(batch, calledAs),
            "sp_primarykeys" => InvokeSpPrimaryKeys(batch, calledAs),
            "sp_table_privileges_ex" => InvokeSpTablePrivilegesEx(batch, calledAs),
            "sp_column_privileges_ex" => InvokeSpColumnPrivilegesEx(batch, calledAs),
            "sp_indexes" => InvokeSpIndexes(batch, calledAs),
            "sp_helpsort" => Uncounted(InvokeSpHelpSort(batch, calledAs)),
            "sp_lock" => Uncounted(InvokeSpLock(batch, calledAs)),
            "sp_monitor" => InvokeSpMonitor(batch, calledAs),
            "sp_MSforeach_worker" => InvokeSpMsForEachWorker(batch, calledAs),
            "sp_helprolemember" => InvokeSpHelpRoleMember(batch, calledAs),
            "sp_droptype" => this.InvokeSpDropType(batch, calledAs),
            "sp_dropserver" => InvokeSpDropServer(batch),
            "sp_droplinkedsrvlogin" => InvokeSpDropLinkedSrvLogin(batch, calledAs),
            "sp_helplinkedsrvlogin" => Uncounted(InvokeSpHelpLinkedSrvLogin(batch, calledAs)),
            "sp_executesql" => ParseSpExecuteSql(batch, returnCodeVar, insertExecSource, procName.Count >= 3 ? procName[procName.Count - 3] : null),
            "sp_fkeys" => Uncounted(InvokeSpFkeys(batch)),
            "sp_fulltext_database" => InvokeSpFullTextDatabase(batch, calledAs),
            "sp_fulltext_load_thesaurus_file" => InvokeSpFullTextLoadThesaurusFile(batch, calledAs),
            "sp_help_fulltext_catalogs" => InvokeSpHelpFullTextCatalogs(batch, calledAs),
            "sp_help_fulltext_columns" => InvokeSpHelpFullTextColumns(batch, calledAs),
            "sp_help_fulltext_system_components" => InvokeSpHelpFullTextSystemComponents(batch, calledAs),
            "sp_help_fulltext_tables" => InvokeSpHelpFullTextTables(batch, calledAs),
            "sp_getapplock" => InvokeSpGetAppLock(batch, returnCodeVar),
            "sp_getbindtoken" => InvokeSpGetBindToken(batch, returnCodeVar),
            "sp_help" => Uncounted(InvokeSpHelp(batch, CalledName(procName))),
            "sp_helpconstraint" => Uncounted(InvokeSpHelpConstraint(batch, CalledName(procName))),
            "sp_helpdb" => Uncounted(InvokeSpHelpDb(batch)),
            "sp_helpdbfixedrole" => InvokeSpHelpDbFixedRole(batch),
            "sp_helpdevice" => InvokeSpHelpDevice(batch),
            "sp_helpextendedproc" => Uncounted(InvokeSpHelpExtendedProc(batch)),
            "sp_helpfile" => Uncounted(InvokeSpHelpFile(batch)),
            "sp_helpfilegroup" => Uncounted(InvokeSpHelpFilegroup(batch)),
            "sp_helpindex" => Uncounted(InvokeSpHelpIndex(batch, CalledName(procName))),
            "sp_helplogins" => InvokeSpHelpLogins(batch),
            "sp_helpntgroup" => InvokeSpHelpNtGroup(batch),
            "sp_helprole" => InvokeSpHelpRole(batch),
            "sp_helprotect" => InvokeSpHelpProtect(batch),
            "sp_helpsrvrole" => InvokeSpHelpSrvRole(batch),
            "sp_helpsrvrolemember" => InvokeSpHelpSrvRoleMember(batch),
            "sp_helpstats" => Uncounted(InvokeSpHelpStats(batch, CalledName(procName))),
            "sp_helptext" => Uncounted(InvokeSpHelpText(batch)),
            "sp_helptrigger" => InvokeSpHelpTrigger(batch),
            "sp_helpuser" => Uncounted(InvokeSpHelpUser(batch)),
            // The worker runs each command under NOCOUNT (probed 2026-10-04
            // against SQL Server 2025).
            "sp_MSforeachdb" => Uncounted(this.InvokeSpMsForEachDb(batch)),
            "sp_MSforeachtable" => Uncounted(this.InvokeSpMsForEachTable(batch)),
            "sp_password" => this.InvokeSpPassword(batch, calledAs),
            "sp_pkeys" => InvokeSpPkeys(batch),
            "sp_table_type_columns_100" => InvokeSpTableTypeColumns(batch, calledAs),
            "sp_table_type_pkeys" => InvokeSpTableTypePkeys(batch, calledAs),
            "sp_table_types" => InvokeSpTableTypes(batch, calledAs),
            "sp_query_store_clear_hints" => InvokeSpQueryStoreHints(batch, set: false),
            "sp_query_store_clear_message_queues" => InvokeSpQueryStoreClearMessageQueues(batch),
            "sp_query_store_consistency_check" => InvokeSpQueryStoreConsistencyCheck(batch),
            "sp_query_store_flush_db" => InvokeSpQueryStoreFlushDb(batch),
            "sp_query_store_force_plan" => InvokeSpQueryStoreForcePlan(batch, force: true),
            "sp_query_store_remove_plan" => InvokeSpQueryStorePlanAction(batch, remove: true),
            "sp_query_store_remove_plan_feedback" => InvokeSpQueryStoreRemovePlanFeedback(batch),
            "sp_query_store_remove_query" => InvokeSpQueryStoreRemoveQuery(batch),
            "sp_query_store_reset_exec_stats" => InvokeSpQueryStorePlanAction(batch, remove: false),
            "sp_query_store_set_hints" => InvokeSpQueryStoreHints(batch, set: true),
            "sp_query_store_unforce_plan" => InvokeSpQueryStoreForcePlan(batch, force: false),
            "sp_recompile" => InvokeSpRecompile(batch, CalledName(procName)),
            "sp_refresh_parameter_encryption" => this.InvokeSpRefreshParameterEncryption(batch),
            "sp_refreshsqlmodule" => this.InvokeSpRefreshSqlModule(batch),
            "sp_refreshview" => this.InvokeSpRefreshView(batch),
            "sp_releaseapplock" => InvokeSpReleaseAppLock(batch, returnCodeVar),
            "sp_revokedbaccess" => this.InvokeSpRevokeDbAccess(batch, calledAs),
            "sp_rename" => this.InvokeSpRename(batch, CalledName(procName)),
            "sp_setapprole" => InvokeSpSetAppRole(batch),
            "sp_settriggerorder" => InvokeSpSetTriggerOrder(batch, calledAs),
            "sp_server_diagnostics" => this.InvokeSpServerDiagnostics(batch, returnCodeVar),
            "sp_server_info" => InvokeSpServerInfo(batch),
            "sp_sequence_get_range" => InvokeSpSequenceGetRange(batch, calledAs, returnCodeVar),
            "sp_serveroption" => InvokeSpServerOption(batch),
            "sp_set_session_context" => InvokeSpSetSessionContext(batch),
            "sp_spaceused" => UncountedResults(InvokeSpSpaceUsed(batch, CalledName(procName))),
            "sp_special_columns" or "sp_special_columns_90" or "sp_special_columns_100" => InvokeSpSpecialColumns(batch, systemProcName),
            "sp_sproc_columns" => InvokeSpSprocColumns(batch, SpColumnsVersion.Classic),
            "sp_sproc_columns_90" => InvokeSpSprocColumns(batch, SpColumnsVersion.V90),
            "sp_sproc_columns_100" => InvokeSpSprocColumns(batch, SpColumnsVersion.V100),
            "sp_statistics" or "sp_statistics_100" => Uncounted(InvokeSpStatistics(batch, systemProcName)),
            "sp_stored_procedures" => InvokeSpStoredProcedures(batch),
            "sp_tablecollations" => InvokeSpTableCollations(batch, systemProcName, SpColumnsVersion.Classic),
            "sp_tablecollations_90" => InvokeSpTableCollations(batch, systemProcName, SpColumnsVersion.V90),
            "sp_tablecollations_100" => InvokeSpTableCollations(batch, systemProcName, SpColumnsVersion.V100),
            "sp_trace_create" => InvokeSpTraceCreate(batch, returnCodeVar),
            "sp_trace_generateevent" => InvokeSpTraceGenerateEvent(batch, returnCodeVar),
            "sp_audit_write" => InvokeSpAuditWrite(batch, returnCodeVar),
            "sp_trace_setevent" => InvokeSpTraceSetEvent(batch, returnCodeVar),
            "sp_trace_setfilter" => InvokeSpTraceSetFilter(batch, returnCodeVar),
            "sp_trace_setstatus" => InvokeSpTraceSetStatus(batch, returnCodeVar),
            "sp_table_privileges" => InvokeSpTablePrivileges(batch),
            "sp_tables" => InvokeSpTables(batch),
            "sp_unbindefault" => InvokeSpUnbind(batch, CalledName(procName), isRule: false),
            "sp_unbindrule" => InvokeSpUnbind(batch, CalledName(procName), isRule: true),
            "sp_unsetapprole" => InvokeSpUnsetAppRole(batch),
            "sp_updateextendedproperty" => InvokeSpExtendedProperty(batch, ExtendedPropertyOp.Update),
            "sp_validname" => InvokeSpValidName(batch, returnCodeVar),
            "sp_who" => InvokeSpWho(batch),
            "sp_who2" => InvokeSpWho2(batch),
            "sp_xml_preparedocument" => InvokeSpXmlPrepareDocument(batch, returnCodeVar),
            "sp_xml_removedocument" => InvokeSpXmlRemoveDocument(batch, returnCodeVar),
            "sp_OACreate" or "sp_OADestroy" or "sp_OAGetErrorInfo" or "sp_OAGetProperty" or "sp_OAMethod" or "sp_OASetProperty" or "sp_OAStop" or "xp_cmdshell"
                or "xp_sysmail_activate" or "xp_sysmail_attachment_load" or "xp_sysmail_format_query"
                => this.InvokeBlockedComponentProcedure(batch, systemProcName, calledAs),
            "sp_cycle_errorlog" => InvokeSpCycleErrorLog(batch, calledAs),
            "sp_enumerrorlogs" => InvokeSpEnumErrorLogs(batch, calledAs, returnCodeVar),
            "sp_MSgetalertinfo" => InvokeSpGetAlertInfo(batch, calledAs),
            "sp_validatelogins" => InvokeSpValidateLogins(batch, calledAs),
            "sp_MStablespace" => InvokeSpMsTableSpace(batch, calledAs),
            "sp_MSindexspace" => InvokeSpMsIndexSpace(batch, calledAs),
            "sp_MShelpindex" => InvokeSpMsHelpIndex(batch, calledAs),
            "sp_MShelptype" => InvokeSpMsHelpType(batch, calledAs),
            "sp_MShelpcolumns" => InvokeSpMsHelpColumns(batch, calledAs),
            "sp_MSdependencies" => InvokeSpMsDependencies(batch, calledAs),
            "sp_grantlogin" => this.InvokeSpGrantLogin(batch, calledAs),
            "sp_denylogin" => this.InvokeSpDenyLogin(batch, calledAs),
            "sp_revokelogin" => this.InvokeSpRevokeLogin(batch, calledAs),
            "xp_logininfo" => InvokeXpLoginInfo(batch, calledAs),
            "sp_readerrorlog" => InvokeSpReadErrorLog(batch, calledAs, returnCodeVar),
            "xp_enumerrorlogs" => InvokeXpEnumErrorLogs(batch, calledAs),
            "xp_logevent" => InvokeXpLogEvent(batch, calledAs, returnCodeVar),
            "xp_readerrorlog" => InvokeXpReadErrorLog(batch, calledAs),
            "xp_create_subdir" => InvokeXpCreateSubdir(batch, calledAs, returnCodeVar),
            "xp_delete_file" => InvokeXpDeleteFile(batch, calledAs, returnCodeVar),
            "xp_delete_files" => InvokeXpDeleteFiles(batch, calledAs, returnCodeVar),
            "xp_dirtree" => InvokeXpDirtree(batch),
            "xp_fileexist" => InvokeXpFileExist(batch),
            "xp_getnetname" => InvokeXpGetNetName(batch),
            "xp_instance_regread" => InvokeXpInstanceRegread(batch, instanceMapped: true),
            "xp_msver" => InvokeXpMsver(batch),
            "xp_qv" => InvokeXpQv(batch, returnCodeVar),
            "xp_regread" => InvokeXpInstanceRegread(batch, instanceMapped: false),
            "xp_regenumvalues" => InvokeXpRegEnum(batch, "xp_regenumvalues", calledAs, instanceMapped: false, values: true),
            "xp_instance_regenumvalues" => InvokeXpRegEnum(batch, "xp_instance_regenumvalues", calledAs, instanceMapped: true, values: true),
            "xp_regenumkeys" => InvokeXpRegEnum(batch, "xp_regenumkeys", calledAs, instanceMapped: false, values: false),
            "xp_instance_regenumkeys" => InvokeXpRegEnum(batch, "xp_instance_regenumkeys", calledAs, instanceMapped: true, values: false),
            "sp_getschemalock" => InvokeSpGetSchemaLock(batch, CalledName(procName)),
            "sp_reset_connection" => InvokeSpResetConnection(batch, CalledName(procName)),
            "sp_releaseschemalock" => InvokeSpReleaseSchemaLock(batch, CalledName(procName)),
            "sp_table_statistics2_rowset" => Uncounted(InvokeOleDbRowsetProcedure(batch, systemProcName, CalledName(procName))!),
            var capture when capture.StartsWith("sp_cdc_", StringComparison.Ordinal) => this.InvokeCaptureProcedure(batch, capture, calledAs, returnCodeVar),
            var agent when IsAgentProcedure(agent) => this.InvokeAgentProcedure(batch, agent, returnCodeVar),
            _ => InvokeOleDbRowsetProcedure(batch, systemProcName, CalledName(procName))
                ?? throw new InvalidOperationException($"{systemProcName} is in SystemProcedureNames but has no dispatch arm."),
        };
        if (systemProc is not null)
        {
            RefuseProcedureFromFunctionBody(batch, systemProcName!);
            systemProc = WithSystemResultOrder(systemProc, systemProcName!);
            if (OpensImplicitTransaction(systemProcName!))
                batch.BeginImplicitTransaction();
            // A system procedure is a procedure scope like any other;
            // sp_executesql frames its own.
            var framesScope = !batch.IsSkipping && !insertExecSource && systemProcName is not ("sp_executesql" or "sp_execute" or "sp_prepexec");
            if (framesScope)
                yield return new SimulatedProcScopeBoundary(isEnter: true);
            var procedureResult = new SystemProcedureResult();
            // A system procedure a database part names runs in that database
            // (probed 2026-10-04 against SQL Server 2025: master..sp_rename
            // looks for its object in master, tempdb..sp_help finds a #temp
            // table); sp_executesql switches for its batch alone.
            if (procName.Count >= 3 && systemProcName != "sp_executesql"
                && batch.Connection.Simulation.Databases.TryGetValue(procName[procName.Count - 3], out var procedureDatabase))
            {
                if (!batch.IsSkipping)
                    procedureDatabase.RejectWhenOffline(batch.Connection);
                systemProc = ModuleDatabaseScope.Enumerate(batch.Connection, procedureDatabase, systemProc);
            }
            batch.SystemProcedureStatus = null;
            var enteredTranCount = batch.Connection.OpenTranCount;
            SimulatedSqlException? endedCallerTransaction = null;
            try
            {
                var attributed = AttributedToSystemProcedure(batch, systemProc, systemProcName!, CalledName(procName), returnCodeVar is null || batch.IsSkipping ? null : batch.GetVariableSlot(returnCodeVar), procedureResult);
                using var produced = AsExtendedProcedure(attributed, systemProcName!, CalledName(procName)).GetEnumerator();
                while (true)
                {
                    try
                    {
                        if (!produced.MoveNext())
                            break;
                    }
                    catch (SimulatedSqlException error) when (error.RaisedBySystemProcedure && !error.AbortsAsUnderXactAbort && !batch.BatchAborted
                        && batch.Connection.OpenTryFrames == 0 && enteredTranCount > 0 && batch.Connection is { TriggerNestLevel: 0, OpenTranCount: 0 })
                    {
                        endedCallerTransaction = error;
                        break;
                    }
                    yield return produced.Current;
                }
            }
            finally
            {
                if (!batch.IsSkipping && !LeavesCatalogUnchanged(systemProcName!))
                    this.CatalogRows.Invalidate();
            }

            // An error that ended the procedure after it rolled the caller's
            // transaction back closes inside the procedure, as its failed
            // statement or its RAISERROR, and Msg 266 then ends the call.
            if (endedCallerTransaction is not null)
            {
                procedureResult.Failed = true;
                batch.SystemProcedureStatus = endedCallerTransaction.SystemProcedureReturnCode;
                yield return new SimulatedErrorOutcome(endedCallerTransaction)
                {
                    DoneKind = endedCallerTransaction.RaisedByProcedureStatement ? StatementDoneKind.SecurityDdlFailed : StatementDoneKind.RaisError,
                    InModule = batch.ProcFrame is not null || batch.TriggerFrame is not null,
                    TransactionEventMark = endedCallerTransaction.TransactionEventMark >= 0 ? endedCallerTransaction.TransactionEventMark : batch.Connection.TransactionEventsRecorded,
                };
            }

            // One whose statement failed returns 1 (probed 2026-10-06 against
            // SQL Server 2025: sp_addrole of a fixed role's name), and one
            // writing a code of its own sends that (sp_getapplock's -999).
            var status = batch.SystemProcedureStatus ?? (procedureResult.Failed ? procedureResult.FailedStatus : 0);

            // One that rolled its caller's transaction back answers Msg 266
            // after its status, as any procedure does (probed 2026-10-17
            // against SQL Server 2025: sp_addrolemember's refusals).
            if (!batch.IsSkipping && enteredTranCount > 0 && batch.Connection is { TriggerNestLevel: 0, OpenTranCount: 0 } && systemProcName is not ("sp_bindsession" or "sp_executesql" or "sp_execute" or "sp_prepexec"))
            {
                if (framesScope)
                    yield return new SimulatedReturnStatus(status) { InModule = batch.ProcFrame is not null || batch.TriggerFrame is not null };
                throw SimulatedSqlException.TransactionCountMismatch(enteredTranCount, 0, CalledName(procName));
            }
            if (framesScope)
                yield return ScopeExit(batch, status);
            // A system procedure that finishes answers 0 to `EXEC @rc = …`
            // (probed 2026-09-25 across sp_help, sp_who, sp_rename and the
            // extended-property procedures), or the status it left; the few
            // with codes of their own write them themselves.
            if (returnCodeVar is not null && !batch.IsSkipping && !procedureResult.Failed
                && !OwnsReturnCode(systemProcName!))
            {
                var slot = batch.GetVariableSlot(returnCodeVar);
                slot.Value = SqlValue.FromInt32(status).CoerceTo(slot.DeclaredType);
            }
            yield break;
        }

        // Args + invocation. Skip-mode runs the arg parser (cursor advance,
        // syntax errors still fire), but suppresses the invocation itself.
        // The trailing WITH option list parses on the same terms.
        var arguments = ParseExecArguments(context, batch, bindsDuplicatesAtCall: true);
        var resultSets = ParseExecuteOptions(batch, insertExecSource, out var recompile);

        if (batch.IsSkipping)
        {
            if (EncryptionDeduction.Current is not null && !namedByVariable)
                this.NoteArgumentEncryption(batch, procName, arguments);
            // A name a variable holds is known only as the body runs, so it
            // draws no Msg 2007, and neither does a temporary procedure's,
            // global or local (probed 2026-10-16 against SQL Server 2025), nor
            // one an INSERT … EXEC calls (probed 2027-01-01).
            if (batch.MissingProcedureReferences is { } missing && !insertExecSource && !namedByVariable && !procName.Leaf.StartsWith('#') && !ResolvesProcedure(batch, procName))
                missing.Add(procName.WithoutOmittedLeading().Written);
            yield break;
        }

        if (CallIsDescribed(batch, resultSets, runsVariable: false))
            yield break;

        // A synonym target expands to its base before resolution, so a synonym
        // over a missing procedure reports Msg 2812 naming the base — real's
        // wording (the synonym name never appears in that message). The synonym
        // itself is carried through as the securable the EXECUTE check runs on.
        var execSynonym = batch.TryResolveSynonym(procName, out var resolvedSynonym) ? resolvedSynonym : null;
        // A temporary procedure answers to its leaf alone, in its messages
        // and as the procedure its errors name (probed 2026-10-16 against SQL
        // Server 2025).
        var temporary = BatchContext.IsLocalTempName(procName.Leaf) || BatchContext.IsGlobalTempName(procName.Leaf);
        var writtenName = temporary ? procName.Leaf : CalledName(procName);
        procName = batch.ExpandSynonym(procName);
        if (!batch.TryResolveProcedure(procName, out var procedure) && !TryResolveFunctionToRun(batch, procName, out procedure))
        {
            // A temporary table of the name is named as tempdb holds it.
            if (temporary)
            {
                throw batch.TryResolveTable(procName, out var temporaryTable)
                    ? SimulatedSqlException.ExecOfNonProcedureObject(temporaryTable.CatalogName, "table")
                    : SimulatedSqlException.CouldNotFindStoredProcedure(procName.Leaf);
            }
            throw NotAProcedure(batch, procName);
        }
        if (groupNumber > 1 && procedure.ClrEntry is null)
        {
            procedure = procedure.Numbered?.GetValueOrDefault(groupNumber)
                ?? throw SimulatedSqlException.CouldNotFindStoredProcedure(procName.WithoutOmittedLeading().Written);
        }

        if (batch.Connection.DescribedPaths is { } paths && !paths.Walks(procedure))
            yield break;

        // Only the procedure's code knows what a CLR procedure returns, so a
        // metadata-only run (sp_describe_first_result_set) can't answer it
        // (probed 2026-09-28 against SQL Server 2025).
        if (procedure.ClrEntry is not null && batch.Connection.FmtOnly)
        {
            var statementEnd = context.Token?.StartIndex ?? context.Command.SentText.Length;
            throw SimulatedSqlException.DescribeFirstResultSetClrProcedure(
                context.Command.SentText[batch.CurrentStatement.StartIndex..statementEnd].TrimEnd());
        }

        if (procedure.Function is null)
            RefuseProcedureFromFunctionBody(batch, procedure.Name);
        var resultSetsSink = ResultSetsSinkFor(batch, resultSets, insertExecSource);
        var invocation = this.InvokeProcedure(
            batch, procedure, arguments, returnCodeVar, execSynonym is null ? writtenName : $"{procedure.Schema.Name}.{procedure.Name}", execSynonym,
            framesScope: !insertExecSource, recompile: recompile,
            streams: batch.SendsAsStatementsEnd && !insertExecSource, resultSetsSink: resultSetsSink);
        if (batch.SuppressDiagnosticsResolution)
            invocation = OutcomesForAnExpression(invocation);
        foreach (var outcome in resultSets?.Shapes is null ? invocation : ApplyResultSetsContract(invocation, resultSetsSink))
            yield return outcome;
        batch.CurrentStatement.SuppressErrorReset = true;
    }

    /// <summary>
    /// The outcomes of a call made in the body of a function an expression
    /// calls, whose errors are the calling statement's as the body's own are
    /// (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static List<SimulatedStatementOutcome> OutcomesForAnExpression(IEnumerable<SimulatedStatementOutcome> call)
    {
        try
        {
            return [.. call];
        }
        catch (SimulatedSqlException error)
        {
            error.ForgetPlace();
            throw;
        }
    }

    /// <summary>
    /// Refuses a call into a database that doesn't exist, whatever it names
    /// there but a temporary procedure, which any database finds.
    /// </summary>
    private static void RequireCalledDatabase(BatchContext batch, MultiPartName procName)
    {
        if (procName.Count == 3 && procName[0].Length > 0 && !procName.Leaf.StartsWith('#') && !batch.Connection.Simulation.Databases.ContainsKey(procName[0]))
            throw SimulatedSqlException.DatabaseDoesNotExist(procName[0], endsBatch: true, state: 4);
    }

    /// <summary>
    /// What <c>EXEC</c> raises for a name that finds nothing it runs: Msg 2809
    /// when it is another object's, Msg 2812 when it is none's.
    /// </summary>
    private static SimulatedSqlException NotAProcedure(BatchContext batch, MultiPartName procName)
    {
        // An aggregate and a table-valued function are named by kind
        // (probed 2026-09-28 and 2026-10-06 against SQL Server 2025).
        _ = batch.TryResolveFunctionName(procName, out var function);
        // A system view or table-valued function is named by its leaf
        // however it was written (probed 2026-10-11 against SQL Server 2025).
        if (function is null)
        {
            if (BatchContext.IsSystemTableValuedFunction(procName))
                return SimulatedSqlException.ExecOfFunctionObject(procName.Leaf, "table valued");
            if (batch.TryResolveCatalogView(procName, out var catalogView, out _))
                return SimulatedSqlException.ExecOfNonProcedureObject(catalogView.Name, "view");
        }
        return function switch
        {
            Schemas.ClrAggregateFunction => SimulatedSqlException.ExecOfFunctionObject(function.Name, "aggregate"),
            Schemas.InlineTableValuedFunction or Schemas.MultiStatementTableValuedFunction or Schemas.ClrTableValuedFunction => SimulatedSqlException.ExecOfFunctionObject(function.Name, "table valued"),
            _ => NonProcedureKind(batch, procName) is { } kind
                ? SimulatedSqlException.ExecOfNonProcedureObject(procName.Leaf, kind)
                : SimulatedSqlException.CouldNotFindStoredProcedure(procName.WithoutOmittedLeading().Written),
        };
    }

    /// <summary>
    /// A scalar or multi-statement function's body may <c>EXEC</c> only a
    /// function or an extended procedure — <c>sp_set_session_context</c>
    /// among them, and <c>sp_executesql</c> where an <c>EXEC</c> runs the
    /// function — and anything else is Msg 557 as the call runs (probed
    /// 2026-10-04 and 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static void RefuseProcedureFromFunctionBody(BatchContext batch, string procedureName)
    {
        if (!batch.IsSkipping && (batch.UdfFrame is not null || batch.ProcFrame is { Function: not null } || batch.MultiStatementTvfBody)
            && !procedureName.StartsWith("xp_", StringComparison.OrdinalIgnoreCase)
            && !procedureName.Equals("sp_set_session_context", StringComparison.OrdinalIgnoreCase)
            && !(batch.ProcFrame is not null && procedureName.Equals("sp_executesql", StringComparison.OrdinalIgnoreCase)))
        {
            throw SimulatedSqlException.OnlyFunctionsExecutableFromFunction();
        }
    }

    /// <summary>
    /// The scalar function <paramref name="name"/> names, as the procedure
    /// <c>EXEC</c> runs it as, a one-part name found as a procedure's is
    /// (probed 2026-10-04 and 2026-10-06 against SQL Server 2025).
    /// </summary>
    private static bool TryResolveFunctionToRun(BatchContext batch, MultiPartName name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Schemas.Procedure? procedure)
    {
        procedure = batch.TryResolveFunctionName(name, out var function) && function is Schemas.ScalarFunction scalar
            ? scalar.ProcedureForm(Volatile.Read(ref batch.Connection.Simulation.SchemaVersion))
            : null;
        return procedure is not null;
    }

    /// <summary>
    /// Whether <paramref name="name"/> names a procedure, a synonym or the
    /// module being created — where a name in a database that doesn't exist
    /// names none.
    /// </summary>
    private static bool ResolvesProcedure(BatchContext batch, MultiPartName name)
    {
        try
        {
            return batch.TryResolveSynonym(name, out _)
                || batch.TryResolveProcedure(name, out _)
                || batch.TryResolveFunctionName(name, out _)
                || (name.Count <= 2 && batch.CurrentDatabase.Collation.Equals(name.Leaf, batch.ErrorProcedureName));
        }
        catch (SimulatedSqlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Parses the EXEC argument list (everything from the first argument
    /// token to the trailing statement boundary). Enforces the positional-
    /// before-named rule (Msg 119) and the no-duplicate-name rule (Msg
    /// 8143) — save for a call to a procedure or function, which counts its
    /// arguments first and judges a repeated name as it binds them
    /// (<paramref name="bindsDuplicatesAtCall"/>). Cursor on entry: first argument token (or the trailing
    /// terminator if the call has no args). Cursor on exit: the trailing
    /// terminator.
    /// </summary>
    private static List<ProcArgument> ParseExecArguments(ParserContext context, BatchContext batch, bool bindsDuplicatesAtCall = false)
    {
        var arguments = new List<ProcArgument>();
        // No args at all — return empty list. The terminator is either `;`,
        // end-of-batch, or a statement-starting keyword — but not THROW, which
        // no keyword starts: `EXEC LogError THROW` passes 'THROW', and the
        // error it meant to raise again is lost (probed 2026-12-31 against SQL
        // Server 2025).
        // Nor does a query in parentheses, the next statement, which `EXEC p
        // (SELECT id FROM t)` runs beside the procedure it was meant to be
        // handed to (probed 2027-01-01).
        if ((IsStatementBoundary(context.Token) && context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Throw })
            || LeadsToSelect(context))
        {
            return arguments;
        }

        var sawNamed = false;
        var seenNames = new HashSet<string>(batch.CurrentDatabase.Collation);
        while (true)
        {
            string? argName = null;

            // Named-arg form: `@name = value`. Peek for the `=` to
            // disambiguate from a bare `@var` positional argument. EOF after
            // the `@name` is legal here (the `@var` is the last positional
            // argument), so use MoveNextOptional and just bail to the
            // positional path if no token follows.
            if (context.Token is AtPrefixedString nameToken)
            {
                var checkpoint = context.SaveCheckpoint();
                context.MoveNextOptional();
                if (context.Token is Operator { Character: '=' })
                {
                    argName = nameToken.Value;
                    // Msg 8143 echoes the first-seen spelling of the name —
                    // probe-confirmed (2026-07-13): `@a=1, @ａ=2` (fullwidth
                    // duplicate under the collation's width folding) reports
                    // "Parameter '@a' was supplied multiple times."
                    if (!bindsDuplicatesAtCall && seenNames.TryGetValue(argName, out var firstSpelling))
                        throw SimulatedSqlException.ParameterSuppliedMultipleTimes(firstSpelling);
                    _ = seenNames.Add(argName);
                    sawNamed = true;
                    context.MoveNextRequired();
                }
                else
                {
                    // Restore — this @var is a positional argument value.
                    context.RestoreCheckpoint(checkpoint);
                }
            }

            if (argName is null && sawNamed)
                throw SimulatedSqlException.MustPassParameterAsNamed(arguments.Count + 1);

            arguments.Add(ParseExecArgument(context, batch, argName));

            if (context.Token is Operator { Character: ',' })
            {
                context.MoveNextRequired();
                continue;
            }
            break;
        }
        return arguments;
    }

    /// <summary>
    /// Whether a parenthesis opens at the cursor, and it or one inside it on a
    /// <c>SELECT</c>: the statement after an <c>EXEC</c>.
    /// </summary>
    private static bool LeadsToSelect(ParserContext context)
    {
        if (context.Token is not Operator { Character: '(' })
            return false;
        var opening = context.SaveCheckpoint();
        while (context.Token is Operator { Character: '(' })
            context.MoveNextOptional();
        var selects = context.Token is ReservedKeyword { Keyword: Keyword.Select };
        context.RestoreCheckpoint(opening);
        return selects;
    }

    /// <summary>
    /// Reads what follows a variable argument, the cursor on the variable,
    /// before the variable binds: a token no argument list continues with is
    /// the syntax error at it (probed 2026-10-21 against SQL Server 2025:
    /// <c>EXEC p @undeclared 1</c> is Msg 102 near '1', not Msg 137).
    /// </summary>
    private static void RejectTokenAfterVariableArgument(ParserContext context)
    {
        var variable = context.SaveCheckpoint();
        context.MoveNextOptional();
        if (context.Token is not (null or Operator { Character: ',' or ')' } or ReservedKeyword { Keyword: Keyword.With } or UnquotedString { ContextualKeyword: ContextualKeyword.Output or ContextualKeyword.Out })
            && !EndsStatement(context.Token))
        {
            throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.RestoreCheckpoint(variable);
    }

    /// <summary>
    /// Parses one EXEC argument value (after any leading <c>@name =</c>).
    /// Accepted forms: a literal token (numeric / string / NULL / boolean),
    /// an <c>@variable</c> reference (with optional trailing <c>OUTPUT</c>
    /// or <c>OUT</c>), or the <c>DEFAULT</c> keyword. An optional leading
    /// <c>+</c>/<c>-</c> sign on numeric literals is accepted (the only
    /// expression operator real SQL Server permits in EXEC args; arithmetic
    /// combiners like <c>@x - 1</c> raise Msg 102). Cursor on entry: the
    /// first token of the argument value; cursor on exit: the trailing
    /// separator (<c>,</c> or terminator).
    /// </summary>
    private static ProcArgument ParseExecArgument(ParserContext context, BatchContext batch, string? name)
    {
        // DEFAULT keyword: caller is explicitly asking to use the param's
        // declared default.
        if (context.Token is ReservedKeyword { Keyword: Keyword.Default })
        {
            context.MoveNextOptional();
            return new ProcArgument(name, isDefault: true, value: SqlValue.Null(SqlType.Int32), outputSlot: null);
        }

        // @@-prefixed niladic function (e.g. @@SERVICENAME, which SSMS's
        // AlwaysOn probe passes to xp_qv). Evaluate the single atom in a
        // column-less runtime context; session-state forms (@@SPID /
        // @@ROWCOUNT / …) read their live value through the batch.
        if (context.Token is DoubleAtPrefixedString)
        {
            var value = Expression.ReadSystemVariable(batch);
            return context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output or ContextualKeyword.Out }
                ? throw SimulatedSqlException.ConstantPassedAsOutput()
                : new ProcArgument(name, isDefault: false, value: value, outputSlot: null);
        }

        // @variable reference — capture the slot (live, so OUTPUT writeback
        // sees the proc's final value), read its value now, and check for a
        // trailing OUTPUT / OUT keyword. When the name resolves to a table
        // variable instead of a scalar, carry the live <see cref="HeapTable"/>
        // through the TVP-arg path; OUTPUT after a table-variable arg is
        // syntactically rejected by real SQL Server (TVP params are
        // implicitly read-only and don't write back).
        if (context.Token is AtPrefixedString varRef)
        {
            RejectTokenAfterVariableArgument(context);
            if (batch.TryGetTableVariable(varRef.Value, out var tableVar))
            {
                context.MoveNextOptional();
                return new ProcArgument(name, isDefault: false, value: SqlValue.Null(SqlType.Int32), outputSlot: null, tableValue: tableVar);
            }
            // Cursor variable argument (`@c OUTPUT` for a cursor parameter):
            // carry the caller's variable name so the invocation can bind the
            // proc's assigned cursor back into it. The trailing OUTPUT keyword
            // is consumed like the scalar path.
            // Without OUTPUT the cursor it holds goes in, and the procedure's
            // never reaches the variable (probed 2026-09-29 and 2026-12-27
            // against SQL Server 2025).
            if (batch.HasCursorVariable(varRef.Value))
            {
                context.MoveNextOptional();
                var output = context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output or ContextualKeyword.Out };
                if (output)
                    context.MoveNextOptional();
                return new ProcArgument(name, isDefault: false, value: SqlValue.Null(SqlType.Int32), outputSlot: null, cursorVariableName: varRef.Value, cursorOutput: output);
            }
            var slot = batch.GetVariableSlot(varRef.Value);
            context.MoveNextOptional();
            VariableSlot? outputSlot = null;
            if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output or ContextualKeyword.Out })
            {
                outputSlot = slot;
                context.MoveNextOptional();
            }
            return new ProcArgument(name, isDefault: false, value: slot.Value, outputSlot: outputSlot, variableName: varRef.Value);
        }

        // Bare literal or sign-prefixed numeric literal. Anything more
        // structured (arithmetic, function call, parens) raises Msg 102
        // through the standard syntax-error path below.
        // A minus takes a number after it, and a plus is none of the grammar
        // (probed 2027-01-01 against SQL Server 2025).
        var negate = context.Token is Operator { Character: '-' };
        if (negate && context.GetNextRequired() is Literal { Value.Type.Category: not SqlTypeCategory.Money })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        SqlValue literalValue;
        var untypedNull = false;
        var numericLiteral = false;
        switch (context.Token)
        {
            case Literal lit:
                literalValue = negate ? NegateLiteral(lit.Value, 0, context.Batch) : lit.Value;
                break;
            case Numeric numeric:
                literalValue = negate ? NegateLiteral(numeric.Value, numeric.IntegerLiteralDigitCount, context.Batch) : numeric.Value;
                numericLiteral = literalValue.Type is DecimalSqlType;
                break;
            case ReservedKeyword { Keyword: Keyword.Null }:
                if (negate) throw SimulatedSqlException.SyntaxErrorNear(context);
                literalValue = SqlValue.Null(SqlType.Int32);
                untypedNull = true;
                break;
            // A bare identifier in EXEC argument position is a legacy T-SQL
            // form: SQL Server treats it as a string constant of the
            // identifier's verbatim (case-preserved) text. Alembic / SSMS emit
            // sp_rename's new-name argument this way (`EXEC sp_rename
            // 'books.title', headline, 'COLUMN'`). Probe-confirmed 2026-07-23.
            case Name identifier when !negate:
                // NEXT VALUE FOR reads as one word to real's lexer, which no
                // argument begins with: Msg 102 at `next` (probed 2026-10-06
                // against SQL Server 2025).
                if (identifier is UnquotedString { ContextualKeyword: ContextualKeyword.Next })
                {
                    var checkpoint = context.SaveCheckpoint();
                    var valueToken = context.GetNextOptional();
                    var forToken = context.GetNextOptional();
                    var opensNextValueFor = valueToken is UnquotedString { ContextualKeyword: ContextualKeyword.Value } && forToken is ReservedKeyword { Keyword: Keyword.For };
                    context.RestoreCheckpoint(checkpoint);
                    if (opensNextValueFor)
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                }
                // The constant is Unicode (probed 2026-10-06 against SQL Server
                // 2025: a sql_variant parameter reads nvarchar).
                literalValue = SqlValue.FromNVarchar(
                    NVarcharSqlType.Get(identifier.Value.Length, batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault),
                    identifier.Value);
                break;
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.MoveNextOptional();
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output or ContextualKeyword.Out })
            throw SimulatedSqlException.ConstantPassedAsOutput();
        return new ProcArgument(name, isDefault: false, value: literalValue, outputSlot: null, isUntypedNull: untypedNull, isNumericLiteral: numericLiteral);
    }

    /// <summary>
    /// A literal written with a minus ahead of it where only a constant may
    /// stand — a procedure's argument, a parameter's default — as the unary
    /// minus has it: of any numeric type, <c>-2147483648</c> an <c>int</c>.
    /// </summary>
    private static SqlValue NegateLiteral(SqlValue value, int integerLiteralDigitCount, BatchContext batch) =>
        value.IsNull || value.Type.Category is not (SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money or SqlTypeCategory.Approximate)
            ? value
            : Parser.Expressions.Negate.Of(new Parser.Expressions.Value(value, integerLiteralDigitCount))
                .Run(new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch));
}

/// <summary>
/// One argument supplied to an EXEC call after parsing. The
/// <see cref="Name"/> is non-null for the named-arg form (<c>@p = expr</c>)
/// and null for positional. <see cref="OutputSlot"/> is non-null when the
/// caller wrote <c>OUTPUT</c> on an <c>@variable</c>-valued arg — the
/// invocation writes the proc's final parameter value back into this slot
/// at exit.
/// </summary>
internal readonly struct ProcArgument(string? name, bool isDefault, SqlValue value, VariableSlot? outputSlot, HeapTable? tableValue = null, string? cursorVariableName = null, bool isUntypedNull = false, bool isNumericLiteral = false, bool cursorOutput = false, string? variableName = null)
{
    /// <summary>
    /// The argument is a literal with a decimal point, or a decimal a client
    /// sent, whose type a conversion error names <c>numeric</c> as real's does
    /// (probed 2026-10-04 and 2026-12-30 against SQL Server 2025: <c>Error
    /// converting data type numeric to int.</c>).
    /// </summary>
    public readonly bool IsNumericLiteral = isNumericLiteral;

    public readonly string? Name = name;

    /// <summary>The scalar variable the argument is, null for any other.</summary>
    public readonly string? VariableName = variableName;

    public readonly bool IsDefault = isDefault;
    public readonly SqlValue Value = value;

    /// <summary>
    /// The argument is the <c>NULL</c> keyword, which has no type for the
    /// parameter's assignment rule to judge; a NULL an ADO.NET or RPC
    /// parameter carries is typed and judged like any value.
    /// </summary>
    public readonly bool IsUntypedNull = isUntypedNull;
    public readonly VariableSlot? OutputSlot = outputSlot;

    /// <summary>
    /// Non-null when the caller passed a cursor variable as the argument for a
    /// cursor parameter — the caller's cursor-variable name (leading <c>@</c>
    /// stripped). With <see cref="CursorOutput"/> (<c>@c OUTPUT</c>) the
    /// invocation binds the cursor the proc body assigned to its cursor
    /// parameter back into this variable at exit.
    /// </summary>
    public readonly string? CursorVariableName = cursorVariableName;

    /// <summary>Whether the cursor variable was written <c>OUTPUT</c>.</summary>
    public readonly bool CursorOutput = cursorOutput;

    /// <summary>
    /// Non-null when the caller passed a table variable (or, eventually, an
    /// ADO.NET <see cref="System.Data.SqlDbType.Structured"/> parameter) as
    /// the argument value. <see cref="Value"/> is ignored when this is set;
    /// the binding path in <see cref="Simulation.InvokeProcedure"/> looks
    /// here first for the corresponding TVP parameter and routes through
    /// the child <see cref="BatchContext.TableVariables"/> dict.
    /// </summary>
    public readonly HeapTable? TableValue = tableValue;
}
