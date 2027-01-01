using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

internal static partial class BuiltInResources
{
    /// <summary>
    /// The 59 full-text languages a stock SQL Server 2025 instance ships in
    /// <c>sys.fulltext_languages</c> (probe-confirmed against the reference).
    /// Static reference data — the same registry every database exposes.
    /// </summary>
    internal static readonly (int Lcid, string Name, Guid WordBreaker, string WordBreakerPath)[] FullTextLanguages =
    [
        (0, "Neutral", new("9faed859-0b30-4434-ae65-412e14a16fb8"), "MSWB7.dll"),
        (1025, "Arabic", new("04cc0dae-b6f8-4086-9b92-635f41b538c0"), "CMICArabicWordBreaker.dll"),
        (1026, "Bulgarian", new("a7f66238-8693-4016-b146-650e93b8797e"), "MSWB7.dll"),
        (1027, "Catalan", new("75eadc14-5867-45a8-8ce0-de646f7bfe51"), "MSWB7.dll"),
        (1028, "Traditional Chinese", new("e9b1df65-08f1-438b-8277-ef462b23a792"), "MSWB70404.dll"),
        (1029, "Czech", new("468bfc77-3876-4a47-a6ff-f5f6e8ea7968"), "MSWB7.dll"),
        (1030, "Danish", new("4645f4f2-6359-4d81-bfb5-dafbf89812b4"), "MSWB7.dll"),
        (1031, "German", new("dfa00c33-bf19-482e-a791-3c785b0149b4"), "MSWB7.dll"),
        (1032, "Greek", new("0f7679e0-1386-493c-af00-dac67b1b16b1"), "MSWB7.dll"),
        (1033, "English", new("9faed859-0b30-4434-ae65-412e14a16fb8"), "MSWB7.dll"),
        (1035, "Finnish", new("08f2f5a6-65ff-44dd-8000-e9343f8fbc07"), "MSWB7.dll"),
        (1036, "French", new("97c2e40b-f712-4084-8dfb-1806c8a87037"), "MSWB7.dll"),
        (1037, "Hebrew", new("f40e93a1-9670-48c6-b814-1b0566a19ab5"), "MSWB7.dll"),
        (1038, "Hungarian", new("e1539a26-c204-405a-9afd-a516b849f91b"), "MSWB7.dll"),
        (1039, "Icelandic", new("78475969-900b-4cc2-9746-b9c3b9e45fc2"), "MSWB7.dll"),
        (1040, "Italian", new("f1589d2a-d2a3-4c27-ae23-ef5686ffe4f8"), "MSWB7.dll"),
        (1041, "Japanese", new("04096682-6ece-4e9e-90c1-52d81f0422ed"), "MSWB70011_v2.dll"),
        (1042, "Korean", new("737fc9b5-bc66-4953-b7db-b79a72a592a5"), "korwbrkr.dll"),
        (1043, "Dutch", new("69483c30-a9af-4552-8f84-a0796ad5285b"), "MSWB7.dll"),
        (1044, "Bokmål", new("2259c480-d589-47e0-94d2-f2e532d24fcc"), "MSWB7.dll"),
        (1045, "Polish", new("0d5ebea3-b982-46b9-9378-4c238262c12c"), "MSWB7.dll"),
        (1046, "Brazilian", new("77b475a5-3793-4e7f-b809-00420fda7e8b"), "MSWB7.dll"),
        (1048, "Romanian", new("b3b2ed45-b065-4a63-9ee3-2fbaa7c0229b"), "MSWB7.dll"),
        (1049, "Russian", new("aaa3d3bd-6de7-4317-91a0-d25e7d3babc3"), "MSWB7.dll"),
        (1050, "Croatian", new("6c59738a-8ed1-4d39-b1cf-d5dc09a5a7ec"), "MSWB7.dll"),
        (1051, "Slovak", new("5c820763-3d0a-4c2a-88d8-0c2f9ae37c2c"), "MSWB7.dll"),
        (1053, "Swedish", new("2799d0dd-0ab5-4e6d-b9dd-f2787225de8d"), "MSWB7.dll"),
        (1054, "Thai", new("f70c0935-6e9f-4ef1-9f06-7876536db900"), "MSWB7001E.dll"),
        (1055, "Turkish", new("54a12380-e78e-4980-bd96-2ef7076b5bb0"), "MSWB7.dll"),
        (1056, "Urdu", new("933788fc-63cd-40b2-b3d1-c7503eb1e2dd"), "MSWB7.dll"),
        (1057, "Indonesian", new("5e0c37fb-d90f-48ee-89f2-fc9d2e6d330c"), "MSWB7.dll"),
        (1058, "Ukrainian", new("f7d519cd-2d4b-40f6-b2fc-67fe005fe83a"), "MSWB7.dll"),
        (1060, "Slovenian", new("fb1374d7-07b3-4c77-a65a-f5fac04b87e7"), "MSWB7.dll"),
        (1061, "Estonian", new("dd14498e-8503-46dc-bb94-c35fbe98e60c"), "MSWB7.dll"),
        (1062, "Latvian", new("fb37b80e-ce48-40f1-8440-d76748c44db7"), "MSWB7.dll"),
        (1063, "Lithuanian", new("7130526b-a1ce-4221-b8dc-6413e92a772c"), "MSWB7.dll"),
        (1066, "Vietnamese", new("f5e89069-8a90-4b80-ab15-e92aa29b75ee"), "MSWB7.dll"),
        (1081, "Hindi", new("aa5bee8c-8c4f-458a-9ecc-95bc16c74aa6"), "MSWB7.dll"),
        (1086, "Malay - Malaysia", new("3a7d6bb6-f0f9-4b54-855b-2012989e098e"), "MSWB7.dll"),
        (1093, "Bengali (India)", new("1d9b4138-3171-4a01-aa2a-bb935e929280"), "MSWB7.dll"),
        (1094, "Punjabi", new("8e868f6f-d2c3-416a-b2a4-2993067e4252"), "MSWB7.dll"),
        (1095, "Gujarati", new("57ccb731-789e-4c65-8cea-e0cdc399a0e1"), "MSWB7.dll"),
        (1097, "Tamil", new("2f1ea773-6adb-4e52-ad2e-13c3b04ccdfc"), "MSWB7.dll"),
        (1098, "Telugu", new("9630d05d-4f9a-44e4-a7b5-20f7c8c04c99"), "MSWB7.dll"),
        (1099, "Kannada", new("58974a06-30bb-4800-9715-b3b12a6e2e43"), "MSWB7.dll"),
        (1100, "Malayalam", new("fd6a88d5-6e25-4380-ac2d-23f0c40c854b"), "MSWB7.dll"),
        (1102, "Marathi", new("95354b74-5a61-4811-8be7-fac674c7476d"), "MSWB7.dll"),
        (2052, "Simplified Chinese", new("e0831c90-bab0-4ca5-b9bd-ea254b538dac"), "MSWB70804.dll"),
        (2057, "British English", new("9faed859-0b30-4434-ae65-412e14a16fb8"), "MSWB7.dll"),
        (2068, "Norwegian", new("2259c480-d589-47e0-94d2-f2e532d24fcc"), "MSWB7.dll"),
        (2070, "Portuguese", new("77b475a5-3793-4e7f-b809-00420fda7e8b"), "MSWB7.dll"),
        (2074, "Serbian (Latin)", new("ec677e4c-41fe-4ff9-8ca3-a449e63745be"), "MSWB7.dll"),
        (2117, "Bangla", new("1d9b4138-3171-4a01-aa2a-bb935e929280"), "MSWB7.dll"),
        (3076, "Chinese (Hong Kong SAR, PRC)", new("e9b1df65-08f1-438b-8277-ef462b23a792"), "MSWB70404.dll"),
        (3082, "Spanish", new("0914ea43-45a5-4d15-834f-10199cdf8793"), "MSWB7.dll"),
        (3098, "Serbian (Cyrillic)", new("ec677e4c-41fe-4ff9-8ca3-a449e63745be"), "MSWB7.dll"),
        (4100, "Chinese (Singapore)", new("e0831c90-bab0-4ca5-b9bd-ea254b538dac"), "MSWB70804.dll"),
        (5124, "Chinese (Macao SAR)", new("e9b1df65-08f1-438b-8277-ef462b23a792"), "MSWB70404.dll"),
        (9242, "Serbian (Sr-Latin)", new("ec677e4c-41fe-4ff9-8ca3-a449e63745be"), "MSWB7.dll"),
    ];

    private static void RegisterFullTextXmlSpatial(Dictionary<string, CatalogView> views)
    {
        void Sys(string name, HeapColumn[] columns, Func<Parser.BatchContext, Database, IEnumerable<SqlValue[]>> rows) =>
            views["sys." + name] = new CatalogView(name, columns, rows);
        // sys.fulltext_catalogs: per-database full-text catalog metadata.
        // Column subset matches Microsoft Learn's documented surface for
        // SQL Server 2022+ (the reference instance doesn't have full-text
        // installed, so probe-confirmation isn't available — column shapes
        // are taken from learn.microsoft.com/sql/relational-databases/system-catalog-views/sys-fulltext-catalogs-transact-sql).
        Sys("fulltext_catalogs",
        [
            new("fulltext_catalog_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, false),
            new("path", SqlType.NVarchar, 260, true),
            new("is_default", SqlType.Bit, null, false),
            new("is_accent_sensitivity_on", SqlType.Bit, null, false),
            new("data_space_id", SqlType.Int32, null, true),
            new("file_id", SqlType.Int32, null, true),
            new("principal_id", SqlType.Int32, null, true),
            new("is_importing", SqlType.Bit, null, false),
        ], EnumerateSysFullTextCatalogs);

        // sys.fulltext_indexes: per-database full-text indexes. One row per
        // indexed table. Column subset from Microsoft Learn.
        Sys("fulltext_indexes",
        [
            new("object_id", SqlType.Int32, null, false),
            new("unique_index_id", SqlType.Int32, null, false),
            new("fulltext_catalog_id", SqlType.Int32, null, true),
            new("is_enabled", SqlType.Bit, null, false),
            new("change_tracking_state", CharSqlType.Get(1, Collation.Baseline, Coercibility.Implicit), 1, true),
            new("change_tracking_state_desc", nvarchar60Catalog, 60, true),
            new("has_crawl_completed", SqlType.Bit, null, false),
            new("crawl_type", charOne, 1, false),
            new("crawl_type_desc", nvarchar60Catalog, 60, true),
            new("crawl_start_date", SqlType.DateTime, null, true),
            new("crawl_end_date", SqlType.DateTime, null, true),
            new("stoplist_id", SqlType.Int32, null, true),
            new("data_space_id", SqlType.Int32, null, false),
            new("property_list_id", SqlType.Int32, null, true),
        ], EnumerateSysFullTextIndexes);

        // sys.fulltext_index_columns: one row per indexed column inside each
        // full-text index. column_id = 1-based storage ordinal of the
        // indexed column; type_column_id = nullable ordinal of the paired
        // doc-extension column for varbinary indexes.
        Sys("fulltext_index_columns",
        [
            new("object_id", SqlType.Int32, null, false),
            new("column_id", SqlType.Int32, null, false),
            new("type_column_id", SqlType.Int32, null, true),
            new("language_id", SqlType.Int32, null, false),
            new("statistical_semantics", SqlType.Int32, null, false),
        ], EnumerateSysFullTextIndexColumns);

        // sys.fulltext_index_catalog_usages: one row per full-text index, the
        // key index and the catalog it lives in (the shape probed 2026-10-05
        // against SQL Server 2025).
        Sys("fulltext_index_catalog_usages",
        [
            new("object_id", SqlType.Int32, null, false),
            new("index_id", SqlType.Int32, null, true),
            new("fulltext_catalog_id", SqlType.Int32, null, false),
        ], static (batch, database) =>
        {
            List<SqlValue[]> rows = [];
            foreach (var (_, schema) in database.Schemas)
            {
                foreach (var table in CatalogTables(schema, batch).OrderBy(t => t.ObjectId))
                {
                    if (table.FullTextIndex is { } index)
                        rows.Add([SqlValue.FromInt32(table.ObjectId), SqlValue.FromInt32(index.UniqueIndexId), SqlValue.FromInt32(index.CatalogId)]);
                }
            }
            return rows;
        });

        Sys("fulltext_stoplists",
        [
            new("stoplist_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, false),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
            new("principal_id", SqlType.Int32, null, true),
        ], static (batch, database) => database.FullTextStoplists.EnumerateValues().OrderBy(static stoplist => stoplist.Id).Select(static stoplist => new[]
        {
            SqlValue.FromInt32(stoplist.Id),
            SqlValue.FromSystemName(stoplist.Name),
            SqlValue.FromDateTime(stoplist.CreateDate),
            SqlValue.FromDateTime(stoplist.ModifyDate),
            SqlValue.FromInt32(stoplist.PrincipalId),
        }));

        // The words of a database's own stoplists, as written.
        Sys("fulltext_stopwords",
        [
            new("stoplist_id", SqlType.Int32, null, false),
            new("stopword", NVarcharSqlType.Get(64, Collation.Get("Latin1_General_BIN"), Coercibility.Implicit), 64, false),
            new("language", SqlType.NVarchar, 128, false),
            new("language_id", SqlType.Int32, null, false),
        ], static (batch, database) =>
        {
            var names = FullTextLanguages.ToDictionary(static language => language.Lcid, static language => SqlValue.FromNVarchar(language.Name));
            return database.FullTextStoplists.EnumerateValues().OrderBy(static stoplist => stoplist.Id).SelectMany(stoplist => stoplist.Words
                .OrderBy(static entry => entry.Stopword, StringComparer.Ordinal)
                .Select(entry => new[] { SqlValue.FromInt32(stoplist.Id), SqlValue.FromNVarchar(entry.Stopword), names[entry.Lcid], SqlValue.FromInt32(entry.Lcid) }));
        });

        // sys.registered_search_property_lists: search property lists aren't
        // built, so the view is empty. SMO's CREATE-scripting full-text-index
        // query LEFT JOINs it by id.

        Sys("registered_search_property_lists",
        [
            new("property_list_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, false),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
            new("principal_id", SqlType.Int32, null, true),
        ], static (batch, database) => []);

        // sys.registered_search_properties: per-search-property-list entries.
        // Search property lists aren't populated (sys.registered_search_
        // property_lists is empty), so this ships empty with the full probe-
        // confirmed shape (SQL Server 2025, 2026-07-16). DacFx references it.
        Sys("registered_search_properties",
        [
            new("property_list_id", SqlType.Int32, null, false),
            new("property_id", SqlType.Int32, null, false),
            new("property_name", NVarcharSqlType.Get(256, Collation.Get("SQL_Latin1_General_CP437_CS_AS"), Coercibility.Implicit), 256, false),
            new("property_set_guid", SqlType.UniqueIdentifier, null, false),
            new("property_int_id", SqlType.Int32, null, false),
            new("property_description", SqlType.NVarchar, 512, true),
        ], static (_, _) => EmptyCatalogRows);

        // sys.fulltext_document_types: the document filters the instance
        // registers (probed 2026-10-06).
        var catalogDefault = Collation.Get("SQL_Latin1_General_CP1_CI_AS");
        Sys("fulltext_document_types",
        [
            new("document_type", NVarcharSqlType.Get(128, catalogDefault, Coercibility.Implicit), 128, false),
            new("class_id", SqlType.UniqueIdentifier, null, false),
            new("path", NVarcharSqlType.Get(260, catalogDefault, Coercibility.Implicit), 260, true),
            new("version", NVarcharSqlType.Get(128, catalogDefault, Coercibility.Implicit), 128, false),
            new("manufacturer", NVarcharSqlType.Get(128, catalogDefault, Coercibility.Implicit), 128, true),
        ], static (_, _) => FullTextDocumentTypes.Select(static type => new[]
        {
            SqlValue.FromNVarchar(type.DocumentType),
            SqlValue.FromGuid(type.ClassId),
            SqlValue.FromNVarchar(type.Path),
            SqlValue.FromNVarchar(type.Version),
            SqlValue.FromNVarchar("Microsoft Corporation"),
        }));

        // sys.fulltext_languages: the per-LCID full-text language registry
        // (the 59 languages a stock SQL Server 2025 instance ships, probed
        // from the reference). DacFx's full-text-index-column reverse-
        // engineering INNER JOINs this view by language_id to resolve the
        // column's language name; an empty view drops the join row and DacFx
        // NREs building the SqlFullTextIndexColumnSpecifier. AW's indexes use
        // LanguageId 1033 (English).
        Sys("fulltext_languages",
        [
            new("lcid", SqlType.Int32, null, false),
            new("name", nvarchar128Baseline, 128, false),
        ], static (batch, database) =>
        {
            _ = (batch, database);
            return FullTextLanguages.Select(static lang => new[]
            {
                SqlValue.FromInt32(lang.Lcid),
                SqlValue.FromSystemName(lang.Name),
            });
        });

        // sys.fulltext_system_stopwords: every language's system stoplist,
        // real's rows verbatim (probed 2026-09-29) — the lists the query
        // pipeline drops noise words by.
        Sys("fulltext_system_stopwords",
        [
            new("stopword", NVarcharSqlType.Get(64, Collation.Get("SQL_Latin1_General_CP1_CI_AS"), Coercibility.Implicit), 64, true),
            new("language_id", SqlType.Int32, null, false),
        ], static (batch, database) =>
        {
            _ = (batch, database);
            return Parser.FullText.FullTextLanguage.SystemStopwords.Select(static row => new[]
            {
                SqlValue.FromNVarchar(row.Stopword),
                SqlValue.FromInt32(row.Lcid),
            });
        });

        // sys.syslanguages: legacy per-language compatibility view, projecting
        // every installed language from Language.All in langid order — the set
        // SET LANGUAGE resolves against, and what a stock instance's
        // default-language configuration (configuration_id 124, value_in_use 0)
        // joins by langid to name the default. The month, abbreviated-month and
        // weekday name lists are each language's own, as real reports them.
        Sys("syslanguages",
        [
            new("langid", SqlType.SmallInt, null, false),
            new("dateformat", SqlType.GetNChar(3), 3, false),
            new("datefirst", SqlType.TinyInt, null, false),
            new("upgrade", SqlType.Int32, null, true),
            new("name", SqlType.NVarchar, 128, false),
            new("alias", SqlType.NVarchar, 128, false),
            new("months", SqlType.NVarchar, 372, true),
            new("shortmonths", SqlType.NVarchar, 132, true),
            new("days", SqlType.NVarchar, 217, true),
            new("lcid", SqlType.Int32, null, false),
            new("msglangid", SqlType.SmallInt, null, false),
        ], static (batch, database) =>
        {
            _ = (batch, database);
            var rows = new List<SqlValue[]>(Language.All.Length);
            foreach (var language in Language.All)
            {
                rows.Add([
                    SqlValue.FromInt16(language.LangId),
                    SqlValue.FromString(SqlType.GetNChar(3), language.DateFormat),
                    SqlValue.FromByte(language.DateFirst),
                    SqlValue.FromInt32(0),
                    SqlValue.FromNVarchar(language.Name),
                    SqlValue.FromNVarchar(language.Alias),
                    SqlValue.FromNVarchar(language.Months),
                    SqlValue.FromNVarchar(language.ShortMonths),
                    SqlValue.FromNVarchar(language.Days),
                    SqlValue.FromInt32(language.Lcid),
                    SqlValue.FromInt16(language.MsgLangId),
                ]);
            }
            return rows;
        });

        // sys.messages: the user messages sp_addmessage registered, in
        // (message_id, language_id) order — a clustered scan's. Real's
        // system rows (16,750 per language, ids below 50000) aren't carried.
        Sys("messages",
        [
            new("message_id", SqlType.Int32, null, false),
            new("language_id", SqlType.SmallInt, null, false),
            new("severity", SqlType.TinyInt, null, true),
            new("is_event_logged", SqlType.Bit, null, false),
            new("text", SqlType.NVarchar, 2048, false),
        ], static (batch, database) =>
        {
            _ = database;
            var registered = batch.Connection.Simulation.UserMessages.ToArray();
            Array.Sort(registered, static (a, b) => a.Key.MessageId != b.Key.MessageId ? a.Key.MessageId.CompareTo(b.Key.MessageId) : a.Key.LanguageId.CompareTo(b.Key.LanguageId));
            var rows = new List<SqlValue[]>(registered.Length);
            foreach (var (key, message) in registered)
            {
                rows.Add([
                    SqlValue.FromInt32(key.MessageId),
                    SqlValue.FromInt16(key.LanguageId),
                    SqlValue.FromByte(message.Severity),
                    SqlValue.FromBoolean(message.IsEventLogged),
                    SqlValue.FromNVarchar(message.Text),
                ]);
            }
            return rows;
        });

        // sys.xml_schema_collections: probe-confirmed 6-col shipped subset
        // against SQL Server 2025 (2026-05-15). Real SQL Server's
        // principal_id column is nullable; the simulator's pre-seeded
        // collections leave it NULL.
        Sys("xml_schema_collections",
        [
            new("xml_collection_id", SqlType.Int32, null, false),
            new("schema_id", SqlType.Int32, null, false),
            new("principal_id", SqlType.Int32, null, true),
            new("name", SqlType.SystemName, 128, false),
            new("create_date", SqlType.DateTime, null, false),
            new("modify_date", SqlType.DateTime, null, false),
        ], EnumerateSysXmlSchemaCollections);

        // sys.xml_indexes: full 26-col shape (probe-confirmed against SQL
        // Server 2025 WideWorldImporters, 2026-07-16). The load-bearing core
        // (identity, primary/secondary discriminator, FOR-PATH/VALUE/PROPERTY
        // classifier) keeps its original positions; the remaining columns
        // DacFx's XML-index reverse-engineering query reads (fill_factor /
        // is_padded / allow_row_locks / allow_page_locks / is_disabled /
        // xml_index_type / xml_index_type_description / path_id + the shared
        // index-admin tail) are appended after them. Values are the
        // fresh-index defaults consistent with the sys.indexes / spatial_index
        // modeled defaults. Real orders using_xml_index_id / secondary_type
        // after the admin flags; the appended layout differs cosmetically but
        // all consumers read by name.
        Sys("xml_indexes",
        [
            new("object_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, true),
            new("index_id", SqlType.Int32, null, false),
            new("type", SqlType.TinyInt, null, false),
            new("type_desc", nvarchar60Catalog, 60, true),
            new("using_xml_index_id", SqlType.Int32, null, true),
            new("secondary_type", CharSqlType.Get(1, Collation.Baseline, Coercibility.Implicit), 1, true),
            new("secondary_type_desc", nvarchar60Catalog, 60, true),
            new("is_primary_key", SqlType.Bit, null, true),
            new("is_unique", SqlType.Bit, null, true),
            new("data_space_id", SqlType.Int32, null, false),
            new("ignore_dup_key", SqlType.Bit, null, true),
            new("is_unique_constraint", SqlType.Bit, null, true),
            new("fill_factor", SqlType.TinyInt, null, false),
            new("is_padded", SqlType.Bit, null, true),
            new("is_disabled", SqlType.Bit, null, true),
            new("is_hypothetical", SqlType.Bit, null, true),
            new("is_ignored_in_optimization", SqlType.Bit, null, true),
            new("allow_row_locks", SqlType.Bit, null, true),
            new("allow_page_locks", SqlType.Bit, null, true),
            new("has_filter", SqlType.Bit, null, false),
            new("filter_definition", NVarcharSqlType.Get(-1, Collation.Baseline, Coercibility.CoercibleDefault), SqlType.MaxLengthSentinel, true),
            new("xml_index_type", SqlType.TinyInt, null, true),
            new("xml_index_type_description", nvarchar60Catalog, 60, true),
            new("path_id", SqlType.Int32, null, true),
            new("auto_created", SqlType.Bit, null, true),
        ], EnumerateSysXmlIndexes);

        // sys.spatial_indexes: probe-confirmed 23-col shape against SQL Server
        // 2025 (2026-05-15). Same shape as sys.indexes except (type, type_desc)
        // are fixed to (4, 'SPATIAL') and the four trailing spatial-specific
        // columns describe the tessellation. The simulator surfaces the
        // load-bearing identity + spatial classification subset; the
        // is_disabled / is_padded / allow_row_locks tail mirrors real values
        // (false / false / true / true) but isn't read by any application
        // path the loader cares about.
        Sys("spatial_indexes",
        [
            new("object_id", SqlType.Int32, null, false),
            new("name", SqlType.SystemName, 128, true),
            new("index_id", SqlType.Int32, null, false),
            new("type", SqlType.TinyInt, null, false),
            new("type_desc", nvarchar60Catalog, 60, true),
            new("is_unique", SqlType.Bit, null, true),
            new("data_space_id", SqlType.Int32, null, false),
            new("ignore_dup_key", SqlType.Bit, null, true),
            new("is_primary_key", SqlType.Bit, null, true),
            new("is_unique_constraint", SqlType.Bit, null, true),
            new("fill_factor", SqlType.TinyInt, null, false),
            new("is_padded", SqlType.Bit, null, true),
            new("is_disabled", SqlType.Bit, null, true),
            new("is_hypothetical", SqlType.Bit, null, true),
            new("is_ignored_in_optimization", SqlType.Bit, null, true),
            new("allow_row_locks", SqlType.Bit, null, true),
            new("allow_page_locks", SqlType.Bit, null, true),
            new("spatial_index_type", SqlType.Int32, null, false),
            new("spatial_index_type_desc", nvarchar60Catalog, 60, true),
            new("tessellation_scheme", nvarchar60Catalog, 60, true),
            new("has_filter", SqlType.Bit, null, false),
            new("filter_definition", NVarcharSqlType.Get(-1, Collation.Baseline, Coercibility.CoercibleDefault), null, true),
            new("auto_created", SqlType.Bit, null, true),
        ], EnumerateSysSpatialIndexes);

        // sys.spatial_index_tessellations: probe-confirmed 16-col shape
        // against SQL Server 2025 (2026-05-15). One row per spatial index
        // carrying the per-index bounding-box + 4-level grid detail.
        Sys("spatial_index_tessellations",
        [
            new("object_id", SqlType.Int32, null, false),
            new("index_id", SqlType.Int32, null, false),
            new("tessellation_scheme", nvarchar60Catalog, 60, true),
            new("bounding_box_xmin", SqlType.Float, null, true),
            new("bounding_box_ymin", SqlType.Float, null, true),
            new("bounding_box_xmax", SqlType.Float, null, true),
            new("bounding_box_ymax", SqlType.Float, null, true),
            new("level_1_grid", SqlType.SmallInt, null, true),
            new("level_1_grid_desc", nvarchar60Catalog, 60, true),
            new("level_2_grid", SqlType.SmallInt, null, true),
            new("level_2_grid_desc", nvarchar60Catalog, 60, true),
            new("level_3_grid", SqlType.SmallInt, null, true),
            new("level_3_grid_desc", nvarchar60Catalog, 60, true),
            new("level_4_grid", SqlType.SmallInt, null, true),
            new("level_4_grid_desc", nvarchar60Catalog, 60, true),
            new("cells_per_object", SqlType.Int32, null, true),
        ], EnumerateSysSpatialIndexTessellations);

        // sys.spatial_reference_systems: real's 393 SRID definitions, verbatim.
        Sys("spatial_reference_systems",
        [
            new("spatial_reference_id", SqlType.Int32, null, true),
            new("authority_name", NVarcharSqlType.Get(128, Collation.Get("Latin1_General_CI_AI"), Coercibility.Implicit), 128, true),
            new("authorized_spatial_reference_id", SqlType.Int32, null, true),
            new("well_known_text", NVarcharSqlType.Get(4000, Collation.Get("Latin1_General_CI_AI"), Coercibility.Implicit), 4000, true),
            new("unit_of_measure", NVarcharSqlType.Get(128, Collation.Get("Latin1_General_CI_AI"), Coercibility.Implicit), 128, true),
            new("unit_conversion_factor", SqlType.Float, null, true),
        ], EnumerateSysSpatialReferenceSystems);
    }

    /// <summary>
    /// Rows for <c>sys.fulltext_catalogs</c>. One row per
    /// <see cref="FullTextCatalog"/> in <see cref="Database.FullTextCatalogs"/>.
    /// Filesystem-placement columns (<c>path</c>, <c>data_space_id</c>,
    /// <c>file_id</c>) surface as NULL — the simulator has no on-disk catalog
    /// storage. <c>is_importing</c> is always false (no concurrent bacpac
    /// import to observe).
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysFullTextCatalogs(Parser.BatchContext batch, Database database)
    {
        var trueBit = SqlValue.FromBoolean(true);
        var falseBit = SqlValue.FromBoolean(false);
        var nullPath = SqlValue.Null(SqlType.NVarchar);
        var nullDataSpaceId = SqlValue.Null(SqlType.Int32);
        var nullFileId = SqlValue.Null(SqlType.Int32);
        foreach (var cat in database.FullTextCatalogs.EnumerateValues().OrderBy(c => c.Id))
        {
            yield return [
                SqlValue.FromInt32(cat.Id),
                SqlValue.FromSystemName(cat.Name),
                nullPath,
                cat.IsDefault ? trueBit : falseBit,
                cat.IsAccentSensitive ? trueBit : falseBit,
                nullDataSpaceId,
                nullFileId,
                SqlValue.FromInt32(cat.PrincipalId),
                falseBit,
            ];
        }
    }

    /// <summary>
    /// Rows for <c>sys.fulltext_indexes</c>. One row per table that has a
    /// <see cref="HeapTable.FullTextIndex"/> populated. <c>is_enabled</c>,
    /// the change-tracking pair and <c>stoplist_id</c> follow the index's DDL;
    /// <c>has_crawl_completed</c> is true (no crawl is performed but the FT
    /// index is "ready" from the catalog's POV); <c>crawl_type</c> = 'F' /
    /// 'FULL_CRAWL'.
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysFullTextIndexes(Parser.BatchContext batch, Database database)
    {
        var charOneType = CharSqlType.Get(1, Collation.Catalog, Coercibility.Implicit);
        var trueBit = SqlValue.FromBoolean(true);
        var falseBit = SqlValue.FromBoolean(false);
        (SqlValue Code, SqlValue Desc)[] tracking =
        [
            (SqlValue.FromChar(charOneType, "A"), SqlValue.FromNVarchar("AUTO")),
            (SqlValue.FromChar(charOneType, "M"), SqlValue.FromNVarchar("MANUAL")),
            (SqlValue.FromChar(charOneType, "O"), SqlValue.FromNVarchar("OFF")),
        ];
        var fullCode = SqlValue.FromChar(charOneType, "F");
        var fullDesc = SqlValue.FromNVarchar("FULL_CRAWL");
        var nullDate = SqlValue.Null(SqlType.DateTime);
        var nullInt = SqlValue.Null(SqlType.Int32);
        // data_space_id points at the filegroup the FT index lives on — always
        // PRIMARY (1) in the simulator's single-filegroup storage model. It
        // must be non-NULL: DacFx's SqlFullTextIndex reverse-engineering query
        // INNER JOINs sys.data_spaces on it, and a NULL drops the parent index
        // element (orphaning its column specifiers → NRE in DacFx).
        var primaryDataSpaceId = SqlValue.FromInt32(Database.PrimaryFilegroupId);
        // stoplist_id = 0 → the built-in SYSTEM stoplist (the default when
        // CREATE FULLTEXT INDEX omits WITH STOPLIST). Probe-confirmed against
        // the reference AW database's sys.fulltext_indexes. A NULL here would
        // make DacFx script IsStopListOff=True (stoplist disabled), diverging
        // from the source which uses the system stoplist (DoUseSystemStopList
        // default).
        var systemStoplistId = SqlValue.FromInt32(0);
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var table in CatalogTables(schema, batch).OrderBy(t => t.ObjectId))
            {
                if (table.FullTextIndex is not { } fti)
                    continue;
                yield return [
                    SqlValue.FromInt32(table.ObjectId),
                    SqlValue.FromInt32(fti.UniqueIndexId),
                    SqlValue.FromInt32(fti.CatalogId),
                    fti.IsEnabled ? trueBit : falseBit,
                    tracking[(int)fti.ChangeTracking].Code,
                    tracking[(int)fti.ChangeTracking].Desc,
                    trueBit,
                    fullCode,
                    fullDesc,
                    nullDate,
                    nullDate,
                    fti.StoplistOff ? nullInt : fti.Stoplist is { } stoplist ? SqlValue.FromInt32(stoplist.Id) : systemStoplistId,
                    primaryDataSpaceId,
                    nullInt,
                ];
            }
        }
    }

    /// <summary>
    /// Rows for <c>sys.fulltext_index_columns</c>. One row per
    /// <see cref="FullTextIndexColumn"/> across every indexed table.
    /// <c>statistical_semantics</c> always 0 (the simulator doesn't
    /// expose the WITH STATISTICAL_SEMANTICS option at the column level
    /// since the index parser parse-and-discards it).
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysFullTextIndexColumns(Parser.BatchContext batch, Database database)
    {
        var noSemantics = SqlValue.FromInt32(0);
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var table in CatalogTables(schema, batch))
            {
                if (table.FullTextIndex is not { } fti)
                    continue;
                foreach (var col in fti.Columns)
                {
                    yield return [
                        SqlValue.FromInt32(table.ObjectId),
                        SqlValue.FromInt32(col.ColumnId),
                        col.TypeColumnId is int tcid ? SqlValue.FromInt32(tcid) : SqlValue.Null(SqlType.Int32),
                        SqlValue.FromInt32(col.LanguageId),
                        noSemantics,
                    ];
                }
            }
        }
    }

    /// <summary>
    /// Rows for <c>sys.xml_schema_collections</c>: the built-in <c>sys</c>
    /// collection every database lists first, then one row per
    /// <see cref="XmlSchemaCollection"/> across every schema.
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysXmlSchemaCollections(Parser.BatchContext batch, Database database)
    {
        // Real dates the sys collection 2009-04-13 12:59:13.390, master's
        // 12:59:08.860, and modifies it at its own install, for which the
        // simulator reports the SQL Server 2025 release date (probed
        // 2026-10-16).
        yield return [
            SqlValue.FromInt32(1),
            SqlValue.FromInt32(Database.SysSchemaId),
            SqlValue.Null(SqlType.Int32),
            SqlValue.FromSystemName("sys"),
            SqlValue.FromDateTime(database.Name.Equals("master", StringComparison.OrdinalIgnoreCase)
                ? new DateTime(2009, 4, 13, 12, 59, 8, 860, DateTimeKind.Utc)
                : new DateTime(2009, 4, 13, 12, 59, 13, 390, DateTimeKind.Utc)),
            SqlValue.FromDateTime(new DateTime(2025, 11, 1, 0, 0, 0, DateTimeKind.Utc)),
        ];
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var coll in schema.XmlSchemaCollections.EnumerateValues().OrderBy(c => c.Id))
            {
                yield return [
                    SqlValue.FromInt32(coll.Id),
                    SqlValue.FromInt32(coll.SchemaId),
                    coll.PrincipalId is int p ? SqlValue.FromInt32(p) : SqlValue.Null(SqlType.Int32),
                    SqlValue.FromSystemName(coll.Name),
                    SqlValue.FromDateTime(coll.CreateDate),
                    SqlValue.FromDateTime(coll.ModifyDate),
                ];
            }
        }
    }

    /// <summary>
    /// Rows for <c>sys.xml_indexes</c>. One row per
    /// <see cref="XmlIndex"/> across every table. type=3 / type_desc='XML'
    /// for both primary and secondary forms (probe-confirmed). The
    /// is_primary_key column surfaces always false — primary xml indexes
    /// aren't xml-typed PKs. <c>index_id</c> comes from real's per-table
    /// 256000+ XML range, and a secondary's <c>using_xml_index_id</c> is its
    /// primary's value from that same range.
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysXmlIndexes(Parser.BatchContext batch, Database database)
    {
        var charOneType = CharSqlType.Get(1, Collation.Catalog, Coercibility.Implicit);
        var typeCode = SqlValue.FromByte(3);
        var typeDesc = SqlValue.FromNVarchar("XML");
        var trueBit = SqlValue.FromBoolean(true);
        var falseBit = SqlValue.FromBoolean(false);
        var pathCode = SqlValue.FromChar(charOneType, "P");
        var pathDesc = SqlValue.FromNVarchar("PATH");
        var valueCode = SqlValue.FromChar(charOneType, "V");
        var valueDesc = SqlValue.FromNVarchar("VALUE");
        var propertyCode = SqlValue.FromChar(charOneType, "R");
        var propertyDesc = SqlValue.FromNVarchar("PROPERTY");
        var nullChar = SqlValue.Null(charOneType);
        var nullDesc = SqlValue.Null(SqlType.NVarchar);
        var nullInt = SqlValue.Null(SqlType.Int32);
        // Appended-column constants: the sys.indexes shape (data_space_id=1
        // PRIMARY), the options the index's WITH list set beside them.
        var oneInt = SqlValue.FromInt32(1);
        var nullFilter = SqlValue.Null(NVarcharSqlType.Get(-1, Collation.Baseline, Coercibility.CoercibleDefault));
        var primaryXmlType = SqlValue.FromByte(0);
        var secondaryXmlType = SqlValue.FromByte(1);
        var primaryXmlDesc = SqlValue.FromNVarchar("PRIMARY_XML");
        var secondaryXmlDesc = SqlValue.FromNVarchar("SECONDARY_XML");
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var table in CatalogTables(schema, batch))
            {
                if (table.XmlIndexes.IsEmpty)
                    continue;
                // Build a quick name→objectId map so secondary indexes can
                // resolve their using_xml_index_id from the recorded
                // UsingPrimaryIndexName.
                var primaryIds = new Dictionary<string, int>(database.Collation);
                foreach (var ix in table.XmlIndexes)
                {
                    if (ix.IsPrimary)
                        primaryIds[ix.Name] = ix.IndexId;
                }
                foreach (var ix in table.XmlIndexes)
                {
                    var usingId = ix.UsingPrimaryIndexName is { } u && primaryIds.TryGetValue(u, out var v)
                        ? SqlValue.FromInt32(v)
                        : nullInt;
                    var (secCode, secDesc) = ix.SecondaryType switch
                    {
                        XmlSecondaryIndexType.Path => (pathCode, pathDesc),
                        XmlSecondaryIndexType.Value => (valueCode, valueDesc),
                        XmlSecondaryIndexType.Property => (propertyCode, propertyDesc),
                        _ => (nullChar, nullDesc),
                    };
                    var (xmlType, xmlDesc) = ix.IsPrimary
                        ? (primaryXmlType, primaryXmlDesc)
                        : (secondaryXmlType, secondaryXmlDesc);
                    yield return [
                        SqlValue.FromInt32(table.ObjectId),
                        SqlValue.FromSystemName(ix.Name),
                        SqlValue.FromInt32(ix.IndexId),
                        typeCode,
                        typeDesc,
                        usingId,
                        secCode,
                        secDesc,
                        falseBit,
                        falseBit,   // is_unique
                        oneInt,     // data_space_id (PRIMARY)
                        falseBit,   // ignore_dup_key
                        falseBit,   // is_unique_constraint
                        SqlValue.FromByte(ix.FillFactor),
                        ix.IsPadded ? trueBit : falseBit,
                        falseBit,   // is_disabled
                        falseBit,   // is_hypothetical
                        falseBit,   // is_ignored_in_optimization
                        ix.AllowRowLocks ? trueBit : falseBit,
                        ix.AllowPageLocks ? trueBit : falseBit,
                        falseBit,   // has_filter
                        nullFilter, // filter_definition
                        xmlType,    // xml_index_type
                        xmlDesc,    // xml_index_type_description
                        // path_id names the promoted path a selective XML
                        // index tracks; an ordinary primary or secondary index
                        // reports NULL (probe-confirmed).
                        nullInt,    // path_id
                        falseBit,   // auto_created
                    ];
                }
            }
        }
    }

    /// <summary>
    /// Rows for <c>sys.spatial_indexes</c>. One row per
    /// <see cref="SpatialIndex"/> across every table. Fixed values:
    /// type=4 / type_desc='SPATIAL', is_unique=false, data_space_id=1
    /// (the simulator's only filegroup), spatial_index_type=3 / 'GEOMETRY' or
    /// 4 / 'GEOGRAPHY' driven by <see cref="SpatialIndexKind"/>. The trailing
    /// admin flags (is_padded / allow_row_locks / etc.) mirror real-server
    /// defaults so applications reading the column shape don't see NULL where
    /// they expect a bool.
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysSpatialIndexes(Parser.BatchContext batch, Database database)
    {
        var typeCode = SqlValue.FromByte(4);
        var typeDesc = SqlValue.FromNVarchar("SPATIAL");
        var trueBit = SqlValue.FromBoolean(true);
        var falseBit = SqlValue.FromBoolean(false);
        var zeroByte = SqlValue.FromByte(0);
        var oneInt = SqlValue.FromInt32(1);
        var nullDesc = SqlValue.Null(NVarcharSqlType.Get(60, Collation.Catalog, Coercibility.Implicit));
        var geometryTypeDesc = SqlValue.FromNVarchar("GEOMETRY");
        var geographyTypeDesc = SqlValue.FromNVarchar("GEOGRAPHY");
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var table in CatalogTables(schema, batch))
            {
                if (table.SpatialIndexes.IsEmpty)
                    continue;
                foreach (var ix in table.SpatialIndexes)
                {
                    yield return [
                        SqlValue.FromInt32(table.ObjectId),
                        SqlValue.FromSystemName(ix.Name),
                        SqlValue.FromInt32(ix.IndexId),
                        typeCode,
                        typeDesc,
                        falseBit,
                        oneInt,
                        falseBit,
                        falseBit,
                        falseBit,
                        zeroByte,
                        falseBit,
                        ix.IsDisabled ? trueBit : falseBit,
                        falseBit,
                        falseBit,
                        trueBit,
                        trueBit,
                        SqlValue.FromInt32((int)ix.Kind),
                        ix.Kind == SpatialIndexKind.Geography ? geographyTypeDesc : geometryTypeDesc,
                        SqlValue.FromNVarchar(ix.TessellationScheme),
                        falseBit,
                        nullDesc,
                        falseBit,
                    ];
                }
            }
        }
    }

    /// <summary>
    /// Rows for <c>sys.spatial_index_tessellations</c>. One row per
    /// spatial index across every table, carrying the bounding box +
    /// 4-level grid detail captured at CREATE time. Levels not specified
    /// in the DDL surface as NULL. The level_*_grid_desc columns mirror
    /// SQL Server's enumeration ('LOW' / 'MEDIUM' / 'HIGH' for codes 1/2/3).
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysSpatialIndexTessellations(Parser.BatchContext batch, Database database)
    {
        var nullDouble = SqlValue.Null(SqlType.Float);
        var nullShort = SqlValue.Null(SqlType.SmallInt);
        var nullDesc = SqlValue.Null(SqlType.NVarchar);
        var nullInt = SqlValue.Null(SqlType.Int32);
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var table in CatalogTables(schema, batch))
            {
                if (table.SpatialIndexes.IsEmpty)
                    continue;
                foreach (var ix in table.SpatialIndexes)
                {
                    yield return [
                        SqlValue.FromInt32(table.ObjectId),
                        SqlValue.FromInt32(ix.IndexId),
                        SqlValue.FromNVarchar(ix.TessellationScheme),
                        ix.BoundingBoxXmin.HasValue ? SqlValue.FromDouble(ix.BoundingBoxXmin.Value) : nullDouble,
                        ix.BoundingBoxYmin.HasValue ? SqlValue.FromDouble(ix.BoundingBoxYmin.Value) : nullDouble,
                        ix.BoundingBoxXmax.HasValue ? SqlValue.FromDouble(ix.BoundingBoxXmax.Value) : nullDouble,
                        ix.BoundingBoxYmax.HasValue ? SqlValue.FromDouble(ix.BoundingBoxYmax.Value) : nullDouble,
                        ix.Level1Grid.HasValue ? SqlValue.FromInt16(ix.Level1Grid.Value) : nullShort,
                        GridLevelDesc(ix.Level1Grid, nullDesc),
                        ix.Level2Grid.HasValue ? SqlValue.FromInt16(ix.Level2Grid.Value) : nullShort,
                        GridLevelDesc(ix.Level2Grid, nullDesc),
                        ix.Level3Grid.HasValue ? SqlValue.FromInt16(ix.Level3Grid.Value) : nullShort,
                        GridLevelDesc(ix.Level3Grid, nullDesc),
                        ix.Level4Grid.HasValue ? SqlValue.FromInt16(ix.Level4Grid.Value) : nullShort,
                        GridLevelDesc(ix.Level4Grid, nullDesc),
                        ix.CellsPerObject.HasValue ? SqlValue.FromInt32(ix.CellsPerObject.Value) : nullInt,
                    ];
                }
            }
        }
    }

    private static SqlValue GridLevelDesc(short? code, SqlValue nullDesc) =>
        code switch
        {
            1 => SqlValue.FromNVarchar("LOW"),
            2 => SqlValue.FromNVarchar("MEDIUM"),
            3 => SqlValue.FromNVarchar("HIGH"),
            _ => nullDesc,
        };

    /// <summary>
    /// Rows for <c>sys.spatial_reference_systems</c>. Real SQL Server
    /// pre-seeds this with ~390 authoritative SRID rows; the simulator
    /// surfaces an empty view (no rows yielded) so the column shape is
    /// reachable but the WKT-laden seed payload doesn't ship.
    /// </summary>
    private static IEnumerable<SqlValue[]> EnumerateSysSpatialReferenceSystems(Parser.BatchContext batch, Database database)
    {
        _ = (batch, database);
        var text = NVarcharSqlType.Get(4000, Collation.Get("Latin1_General_CI_AI"), Coercibility.Implicit);
        var name = NVarcharSqlType.Get(128, Collation.Get("Latin1_General_CI_AI"), Coercibility.Implicit);
        foreach (var system in Storage.Spatial.SpatialReferenceSystem.All)
        {
            yield return [
                SqlValue.FromInt32(system.Srid),
                SqlValue.FromNVarchar(name, system.AuthorityName),
                SqlValue.FromInt32(system.AuthoritySrid),
                SqlValue.FromNVarchar(text, system.WellKnownText),
                SqlValue.FromNVarchar(name, system.UnitOfMeasure),
                SqlValue.FromDouble(system.UnitConversionFactor),
            ];
        }
    }
}
