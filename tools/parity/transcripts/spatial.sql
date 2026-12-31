-- ## spatial 1 k000
select geography::Point(47.65, -122.34, 4326).STAsText();
go

-- ## spatial 2 k001
select geography::Point(47.65, -122.34, 4326).ToString();
go

-- ## spatial 3 k002
select geography::Point(91, 0, 4326).STAsText();
go

-- ## spatial 4 k003
select geography::Point(-90, 180, 4326).STAsText();
go

-- ## spatial 5 k004
select geography::Point(0, 181, 4326).STAsText();
go

-- ## spatial 6 k005
select geography::Point(0, -540, 4326).STAsText();
go

-- ## spatial 7 k006
select geography::Point(0, 0, 0).STAsText();
go

-- ## spatial 8 k007
select geography::Point(0, 0, 4269).STSrid;
go

-- ## spatial 9 k008
select geography::Point(0, 0, 1).STAsText();
go

-- ## spatial 10 k009
select geography::Point(null, 0, 4326).STAsText();
go

-- ## spatial 11 k010
select geography::Point(0, 0, null).STAsText();
go

-- ## spatial 12 k011
select geography::Point('1', '2', 4326).STAsText();
go

-- ## spatial 13 k012
select geography::Point(1, 2).STAsText();
go

-- ## spatial 14 k013
select geometry::Point(1, 2, 0).STAsText();
go

-- ## spatial 15 k014
select geometry::Point(1, 2, -1).STAsText();
go

-- ## spatial 16 k015
select geometry::Point(1e308, -1e308, 0).STAsText();
go

-- ## spatial 17 k016
select geometry::Point(1.5, 2.25, 4326).STSrid;
go

-- ## spatial 18 k017
select geometry::Point(1, 2, 0).STX;
go

-- ## spatial 19 k018
select geometry::Point(1, 2, 0).STY;
go

-- ## spatial 20 k019
select geography::Point(47.65, -122.34, 4326).Lat;
go

-- ## spatial 21 k020
select geography::Point(47.65, -122.34, 4326).Long;
go

-- ## spatial 22 k021
select geography::STGeomFromText('POINT(-122.34 47.65)', 4326).Lat;
go

-- ## spatial 23 k022
select geography::STGeomFromText('POINT(-122.34 47.65)', 4326).Long;
go

-- ## spatial 24 k023
select geography::STGeomFromText('POINT(47.65 -122.34)', 4326).STAsText();
go

-- ## spatial 25 k024
select geography::STGeomFromText('POINT(0 0)', 0).STAsText();
go

-- ## spatial 26 k025
select geography::STGeomFromText('POINT(0 0)', 999999).STSrid;
go

-- ## spatial 27 k026
select geography::STGeomFromText('POINT(0 0)', 1000000).STSrid;
go

-- ## spatial 28 k027
select geography::STGeomFromText('POINT(0 0)', -1).STSrid;
go

-- ## spatial 29 k028
select geography::STGeomFromText('POINT(0 0)', 4326.7).STSrid;
go

-- ## spatial 30 k029
select geography::STGeomFromText('POINT(0 0)', null).STSrid;
go

-- ## spatial 31 k030
select geography::STGeomFromText(null, 4326).STAsText();
go

-- ## spatial 32 k031
select geography::STGeomFromText('POINT(0 0)').STAsText();
go

-- ## spatial 33 k032
select geography::Parse('POINT(1 2)').STSrid;
go

-- ## spatial 34 k033
select geometry::Parse('POINT(1 2)').STSrid;
go

-- ## spatial 35 k034
select geography::Parse(null).STAsText();
go

-- ## spatial 36 k035
select geometry::Parse('POINT (1 2 3)').STAsText();
go

-- ## spatial 37 k036
select geometry::Parse('POINT (1 2 3 4)').ToString();
go

-- ## spatial 38 k037
select geometry::Parse('POINT (1 2 NULL 4)').AsTextZM();
go

-- ## spatial 39 k038
select geometry::Parse('POINT (1 2 3 4)').Z;
go

-- ## spatial 40 k039
select geometry::Parse('POINT (1 2 3 4)').M;
go

-- ## spatial 41 k040
select geometry::Parse('POINT (1 2)').Z;
go

-- ## spatial 42 k041
select geometry::Parse('point(1 2)').STAsText();
go

-- ## spatial 43 k042
select geometry::Parse('  POINT  ( 1   2 ) ').STAsText();
go

-- ## spatial 44 k043
select geometry::Parse('POINT(1,2)').STAsText();
go

-- ## spatial 45 k044
select geometry::Parse('POINT(1)').STAsText();
go

-- ## spatial 46 k045
select geometry::Parse('POINT()').STAsText();
go

-- ## spatial 47 k046
select geometry::Parse('POINT EMPTY').STAsText();
go

-- ## spatial 48 k047
select geometry::Parse('POINT(a b)').STAsText();
go

-- ## spatial 49 k048
select geometry::Parse('PONT(1 2)').STAsText();
go

-- ## spatial 50 k049
select geometry::Parse('POINT(1 2) x').STAsText();
go

-- ## spatial 51 k050
select geometry::Parse('').STAsText();
go

-- ## spatial 52 k051
select geometry::Parse('LINESTRING(0 0)').STAsText();
go

-- ## spatial 53 k052
select geometry::Parse('LINESTRING(0 0, 1 1)').STAsText();
go

-- ## spatial 54 k053
select geometry::Parse('LINESTRING(0 0, 0 0)').STAsText();
go

-- ## spatial 55 k054
select geometry::Parse('LINESTRING(0 0, 0 0)').STIsValid();
go

-- ## spatial 56 k055
select geometry::Parse('POLYGON((0 0, 1 0, 1 1, 0 0))').STAsText();
go

-- ## spatial 57 k056
select geometry::Parse('POLYGON((0 0, 1 0, 1 1))').STAsText();
go

-- ## spatial 58 k057
select geometry::Parse('POLYGON((0 0, 1 0, 1 1, 0 1))').STAsText();
go

-- ## spatial 59 k058
select geometry::Parse('POLYGON((0 0, 1 0, 0 0))').STAsText();
go

-- ## spatial 60 k059
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').STIsValid();
go

-- ## spatial 61 k060
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').STArea();
go

-- ## spatial 62 k061
select geometry::Parse('MULTIPOINT((1 2), (3 4))').STAsText();
go

-- ## spatial 63 k062
select geometry::Parse('MULTIPOINT(1 2, 3 4)').STAsText();
go

-- ## spatial 64 k063
select geometry::Parse('MULTILINESTRING((0 0, 1 1), (2 2, 3 3))').STAsText();
go

-- ## spatial 65 k064
select geometry::Parse('MULTIPOLYGON(((0 0, 1 0, 1 1, 0 0)), ((2 2, 3 2, 3 3, 2 2)))').STAsText();
go

-- ## spatial 66 k065
select geometry::Parse('GEOMETRYCOLLECTION(POINT(1 1), LINESTRING(0 0, 1 1))').STAsText();
go

-- ## spatial 67 k066
select geometry::Parse('GEOMETRYCOLLECTION EMPTY').STAsText();
go

-- ## spatial 68 k067
select geometry::Parse('CIRCULARSTRING(0 0, 1 1, 2 0)').STAsText();
go

-- ## spatial 69 k068
select geometry::Parse('FULLGLOBE').STAsText();
go

-- ## spatial 70 k069
select geography::Parse('FULLGLOBE').STAsText();
go

-- ## spatial 71 k070
select geography::Parse('FULLGLOBE').STArea();
go

-- ## spatial 72 k071
select geography::Parse('POLYGON((0 0, 0 10, 10 10, 10 0, 0 0))').STAsText();
go

-- ## spatial 73 k072
select geography::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STArea();
go

-- ## spatial 74 k073
select geography::Parse('POLYGON((0 0, 0 10, 10 10, 10 0, 0 0))').STArea();
go

-- ## spatial 75 k074
select geography::Parse('POLYGON((0 0, 0 10, 10 10, 10 0, 0 0))').ReorientObject().STArea();
go

-- ## spatial 76 k075
select geography::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').EnvelopeAngle();
go

-- ## spatial 77 k076
select geography::Parse('POLYGON((0 0, 0 10, 10 10, 10 0, 0 0))').EnvelopeAngle();
go

-- ## spatial 78 k077
select geography::Parse('LINESTRING(0 0, 180 0)').STAsText();
go

-- ## spatial 79 k078
select geography::Parse('LINESTRING(0 0, 0 0)').STAsText();
go

-- ## spatial 80 k079
select geography::Parse('POINT(0 91)').STAsText();
go

-- ## spatial 81 k080
select geography::Parse('POINT(181 0)').STAsText();
go

-- ## spatial 82 k081
select geography::Parse('POINT(-181 0)').STAsText();
go

-- ## spatial 83 k082
select geography::Parse('POINT(360 0)').STAsText();
go

-- ## spatial 84 k083
select geography::Parse('POINT(0 -90.0000001)').STAsText();
go

-- ## spatial 85 k084
select geometry::STGeomFromText('POINT(1 2)', 0).STAsBinary();
go

-- ## spatial 86 k085
select geography::STGeomFromText('POINT(1 2)', 4326).STAsBinary();
go

-- ## spatial 87 k086
select geometry::STGeomFromWKB(0x010100000000000000000000400000000000000840, 0).STAsText();
go

-- ## spatial 88 k087
select geometry::STGeomFromWKB(0x0101, 0).STAsText();
go

-- ## spatial 89 k088
select geography::STGeomFromWKB(0x010100000000000000000000400000000000000840, 4326).STAsText();
go

-- ## spatial 90 k089
select geometry::STPointFromText('POINT(1 2)', 0).STAsText();
go

-- ## spatial 91 k090
select geometry::STPointFromText('LINESTRING(1 2, 3 4)', 0).STAsText();
go

-- ## spatial 92 k091
select geometry::STLineFromText('LINESTRING(1 2, 3 4)', 0).STAsText();
go

-- ## spatial 93 k092
select geometry::STPolyFromText('POLYGON((0 0, 1 0, 1 1, 0 0))', 0).STAsText();
go

-- ## spatial 94 k093
select geometry::STMPointFromText('MULTIPOINT((1 2))', 0).STAsText();
go

-- ## spatial 95 k094
select geometry::STGeomCollFromText('GEOMETRYCOLLECTION(POINT(1 2))', 0).STAsText();
go

-- ## spatial 96 k095
select cast('POINT(1 2)' as geometry).STAsText();
go

-- ## spatial 97 k096
select cast('POINT(1 2)' as geography).STSrid;
go

-- ## spatial 98 k097
select convert(geometry, 'POINT(1 2)').STAsText();
go

-- ## spatial 99 k098
select cast(geometry::Point(1, 2, 0) as varchar(100));
go

-- ## spatial 100 k099
select cast(geography::Point(1, 2, 4326) as nvarchar(max));
go

-- ## spatial 101 k100
select cast(geometry::Point(1, 2, 0) as varbinary(max));
go

-- ## spatial 102 k101
select cast(geography::Point(1, 2, 4326) as varbinary(max));
go

-- ## spatial 103 k102
select cast(0xE6100000010C000000000000F03F0000000000000040 as geography).STAsText();
go

-- ## spatial 104 k103
select cast(0x00000000010C000000000000F03F0000000000000040 as geometry).STAsText();
go

-- ## spatial 105 k104
select cast(0x01 as geometry).STAsText();
go

-- ## spatial 106 k105
select cast(geometry::Point(1, 2, 0) as geography).STAsText();
go

-- ## spatial 107 k106
select cast(geography::Point(1, 2, 4326) as geometry);
go

-- ## spatial 108 k107
select cast(1 as geometry);
go

-- ## spatial 109 k108
select cast(geometry::Point(1, 2, 0) as int);
go

-- ## spatial 110 k109
select try_cast('POINT(1 2)' as geometry).STAsText();
go

-- ## spatial 111 k110
select try_cast('nope' as geometry);
go

-- ## spatial 112 k111
select try_convert(geography, 'POINT(1 2)').STAsText();
go

-- ## spatial 113 k112
select geometry::Point(1, 2, 0);
go

-- ## spatial 114 k113
select geography::Point(1, 2, 4326);
go

-- ## spatial 115 k114
select geometry::Parse('POINT(1.0 2.50)').STAsText();
go

-- ## spatial 116 k115
select geometry::Parse('POINT(1e3 -2.5E-3)').STAsText();
go

-- ## spatial 117 k116
select geometry::Parse('POINT(0.1 0.2)').STAsText();
go

-- ## spatial 118 k117
select geometry::Parse('POINT(123456789012345 1)').STAsText();
go

-- ## spatial 119 k118
select geometry::Parse('POINT(-0 0)').STAsText();
go

-- ## spatial 120 k119
select geometry::Parse('POINT(1.23456789012345678 2)').STAsText();
go

-- ## spatial 121 k120
select geography::Point(47.6062095, -122.3320708, 4326).STAsText();
go

-- ## spatial 122 k121
select geography::Point(1.0/3, 2.0/3, 4326).ToString();
go

-- ## spatial 123 k122
select geometry::UnionAggregate(null);
go

-- ## spatial 124 k123
select geometry::Bogus('POINT(1 2)');
go

-- ## spatial 125 k124
select geography::STGeomFromText('POINT(0 0)', 4326, 1);
go

-- ## spatial 126 k125
select geometry::STGeomFromText('POINT(0 0)');
go

-- ## spatial 127 k126
select geometry::Point(1, 2);
go

-- ## spatial 128 k127
select geography::Point(1, 2, 4326, 0);
go

-- ## spatial 129 g_bbox
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 100, 100));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 130 g_bbox_named
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (xmin = 0, ymin = 0, xmax = 100, ymax = 100));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 131 g_bbox_bare
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with bounding_box = (0, 0, 100, 100);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 132 g_nobbox
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 133 g_grid_nobbox
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) using geometry_grid;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 134 g_grid
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) using geometry_grid with (bounding_box = (0, 0, 10, 10), grids = (low, medium, high, high), cells_per_object = 64);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 135 g_grid_named
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) using geometry_grid with (bounding_box = (0, 0, 10, 10), grids = (level_1 = low, level_3 = high));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 136 g_auto_grids
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) using geometry_auto_grid with (bounding_box = (0, 0, 10, 10), grids = (low, low, low, low));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 137 g_cells_0
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 10, 10), cells_per_object = 0);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 138 g_cells_8192
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 10, 10), cells_per_object = 8192);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 139 g_cells_8193
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 10, 10), cells_per_object = 8193);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 140 g_bbox_inverted
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (10, 10, 0, 0));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 141 g_bbox_flat
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 0, 10));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 142 g_bbox_3
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 10));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 143 g_bbox_neg
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (-180, -90, 180, 90));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 144 g_bbox_dec
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0.5, 0.25, 10.75, 10));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 145 h_basic
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 146 h_grid
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) using geography_grid with (grids = (medium, medium, medium, medium), cells_per_object = 16);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 147 h_bbox
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (bounding_box = (0, 0, 10, 10));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 148 h_geom_scheme
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) using geometry_grid;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 149 g_geog_scheme
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) using geography_grid;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 150 h_auto
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) using geography_auto_grid;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 151 h_auto_grids
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) using geography_auto_grid with (grids = (low, low, low, low));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 152 bad_scheme
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) using nosuch_grid;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 153 non_spatial
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (n);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 154 missing_col
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (zz);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 155 two_cols
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g, h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 156 missing_table
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.nosuch (g);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 157 dup_name
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); create spatial index si on dbo.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 158 dup_name_rel
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create index si on dbo.s (n); create spatial index si on dbo.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 159 two_on_col
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); create spatial index si2 on dbo.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 160 both_cols
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); create spatial index si2 on dbo.s (g) with (bounding_box = (0, 0, 1, 1));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 161 grids_bad
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (grids = (huge));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 162 grids_five
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (grids = (low, low, low, low, low));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 163 grids_num
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (grids = (1, 2, 3, 2));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 164 opt_fillfactor
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (fillfactor = 80, pad_index = on);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 165 opt_online
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (online = on);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 166 opt_sort
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (sort_in_tempdb = on, drop_existing = off, allow_row_locks = off);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 167 opt_compress
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (data_compression = page);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 168 opt_bad
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (nosuch = on);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 169 opt_ignore_dup
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (ignore_dup_key = on);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 170 opt_maxdop
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (maxdop = 1, statistics_norecompute = on);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 171 on_primary
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) on [primary];
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 172 drop
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); drop index si on dbo.s;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 173 drop_dot
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); drop index dbo.s.si;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 174 drop_missing
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
drop index si on dbo.s;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 175 drop_pk
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); alter table dbo.s drop constraint pk_s;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 176 drop_col
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); alter table dbo.s drop column h;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 177 alter_col
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); alter table dbo.s alter column h geography null;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 178 disable
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); alter index si on dbo.s disable;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 179 rebuild
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); alter index si on dbo.s rebuild;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 180 reorg
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); alter index si on dbo.s reorganize;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 181 alter_all
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); alter index all on dbo.s rebuild;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 182 drop_existing
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); create spatial index si on dbo.s (h) using geography_grid with (drop_existing = on);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 183 heap
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create table dbo.hp (id int, h geography); create spatial index si on dbo.hp (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 184 nc_pk
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create table dbo.hp (id int not null primary key nonclustered, h geography); create spatial index si on dbo.hp (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 185 ci_not_pk
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create table dbo.hp (id int not null, h geography); create unique clustered index cx on dbo.hp (id); create spatial index si on dbo.hp (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 186 composite_pk
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create table dbo.hp (a int not null, b int not null, h geography, constraint pk primary key (a, b)); create spatial index si on dbo.hp (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 187 wide_pk
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create table dbo.hp (a varchar(900) not null primary key, h geography); create spatial index si on dbo.hp (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 188 pk_string
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create table dbo.hp (a varchar(10) not null primary key, h geography); create spatial index si on dbo.hp (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 189 temp
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create table #hp (id int primary key, h geography); create spatial index si on #hp (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 190 view
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
exec('create view dbo.v with schemabinding as select id, h from dbo.s'); create spatial index si on dbo.v (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 191 computed
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
alter table dbo.s add c as h.STBuffer(1); create spatial index si on dbo.s (c);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 192 computed_p
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
alter table dbo.s add c as geography::Point(n, n, 4326) persisted; create spatial index si on dbo.s (c);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 193 with_data
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
insert dbo.s values (1, 'POINT(1 1)', 'POINT(1 1)', 1), (2, null, null, 2); create spatial index si on dbo.s (h); create spatial index si2 on dbo.s (g) with (bounding_box = (0, 0, 5, 5));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 194 with_invalid
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
insert dbo.s values (1, 'POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))', null, 1); create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 5, 5));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 195 insert_after
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 5, 5)); insert dbo.s values (1, 'POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))', null, 1); select count(*) from dbo.s;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 196 filter
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) where n > 0;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 197 unique
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create unique spatial index si on dbo.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 198 clustered
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create clustered spatial index si on dbo.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 199 asc
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h asc);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 200 include
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) include (n);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 201 hint_use
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); select id from dbo.s with (index(si)) where h.STDistance(geography::Point(0, 0, 4326)) < 10;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 202 hint_use_bad
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); select id from dbo.s with (index(si));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 203 sys_indexes
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); select name, type, type_desc, is_unique from sys.indexes where object_id = object_id('dbo.s') order by index_id;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 204 sys_index_cols
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); select i.name, col_name(ic.object_id, ic.column_id), ic.key_ordinal from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id where ic.object_id = object_id('dbo.s') order by i.index_id;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 205 helpindex
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); exec sp_helpindex 'dbo.s';
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 206 indexprop
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h); select indexproperty(object_id('dbo.s'), 'si', 'IsClustered'), indexproperty(object_id('dbo.s'), 'si', 'IsUnique'), indexproperty(object_id('dbo.s'), 'si', 'IndexDepth');
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 207 schema_s
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create schema x; create table x.s (id int primary key, h geography); create spatial index si on x.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 208 tran_rb
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
begin tran; create spatial index si on dbo.s (h); rollback;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 209 name_long
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index [sssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssssss] on dbo.s (h);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 210 syntax_noparen
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s h;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 211 syntax_using_after
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (cells_per_object = 16) using geography_grid;
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 212 cells_neg
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (cells_per_object = -1);
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 213 cells_str
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (h) with (cells_per_object = 'x');
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 214 bbox_twice
create table dbo.s (id int not null constraint pk_s primary key, g geometry, h geography, n int);
go
create spatial index si on dbo.s (g) with (bounding_box = (0, 0, 1, 1), bounding_box = (0, 0, 2, 2));
go
select name, index_id, type_desc, spatial_index_type_desc, tessellation_scheme, is_disabled, has_filter from sys.spatial_indexes order by name;
select object_name(object_id) t, tessellation_scheme, bounding_box_xmin, bounding_box_ymin, bounding_box_xmax, bounding_box_ymax, level_1_grid_desc, level_2_grid_desc, level_3_grid_desc, level_4_grid_desc, cells_per_object from sys.spatial_index_tessellations order by 1;
go

-- ## spatial 215 m000
select geography::Point(47.6062, -122.3321, 4326).STDistance(geography::Point(40.7128, -74.0060, 4326));
go

-- ## spatial 216 m001
select geography::Point(40.7128, -74.0060, 4326).STDistance(geography::Point(51.5074, -0.1278, 4326));
go

-- ## spatial 217 m002
select geography::Point(47.6062, -122.3321, 4326).STDistance(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 218 m003
select geography::Point(47.6062, -122.3321, 4326).STDistance(null);
go

-- ## spatial 219 m004
select geography::Point(47.6062, -122.3321, 4326).STDistance(geography::Point(47.6062, -122.3321, 4269));
go

-- ## spatial 220 m005
select geography::Point(47.6062, -122.3321, 4326).STDistance(geometry::Point(1, 2, 0));
go

-- ## spatial 221 m006
select geography::Point(47.6062, -122.3321, 4326).STDistance('POINT(-74 40)');
go

-- ## spatial 222 m007
select geometry::Point(0, 0, 0).STDistance(geometry::Point(3, 4, 0));
go

-- ## spatial 223 m008
select geometry::Point(0, 0, 0).STDistance(geometry::Point(3, 4, 1));
go

-- ## spatial 224 m009
select geometry::Point(5, 5, 0).STDistance(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))'));
go

-- ## spatial 225 m010
select geometry::Point(15, 5, 0).STDistance(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))'));
go

-- ## spatial 226 m011
select geometry::Point(3, 3, 0).STDistance(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 4 2, 4 4, 2 4, 2 2))'));
go

-- ## spatial 227 m012
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STDistance(geometry::Point(3, 0, 0));
go

-- ## spatial 228 m013
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STDistance(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 229 m014
select geography::Parse('LINESTRING(-122.36 47.60, -122.30 47.65)').STDistance(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 230 m015
select geography::Point(0, 0, 4326).STDistance(geography::Point(0, 180, 4326));
go

-- ## spatial 231 m016
select geography::Point(90, 0, 4326).STDistance(geography::Point(-90, 0, 4326));
go

-- ## spatial 232 m017
select geography::Point(0, 0, 4326).STDistance(geography::Point(0, 1, 4326));
go

-- ## spatial 233 m018
select geography::Point(0, 0, 4326).STDistance(geography::Point(1, 0, 4326));
go

-- ## spatial 234 m019
select geography::Point(0, 0, 104001).STDistance(geography::Point(0, 1, 104001));
go

-- ## spatial 235 m020
select geography::Point(0, 0, 4269).STDistance(geography::Point(0, 1, 4269));
go

-- ## spatial 236 m021
select geography::Point(0, 0, 4267).STDistance(geography::Point(0, 1, 4267));
go

-- ## spatial 237 m022
select geography::Point(0, 0, 4258).STDistance(geography::Point(0, 1, 4258));
go

-- ## spatial 238 m023
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STArea();
go

-- ## spatial 239 m024
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 4 2, 4 4, 2 4, 2 2))').STArea();
go

-- ## spatial 240 m025
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STArea();
go

-- ## spatial 241 m026
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STLength();
go

-- ## spatial 242 m027
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STLength();
go

-- ## spatial 243 m028
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 4 2, 4 4, 2 4, 2 2))').STLength();
go

-- ## spatial 244 m029
select geometry::Point(1, 1, 0).STLength();
go

-- ## spatial 245 m030
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STArea();
go

-- ## spatial 246 m031
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STLength();
go

-- ## spatial 247 m032
select geography::Parse('LINESTRING(-122.36 47.60, -122.30 47.65)').STLength();
go

-- ## spatial 248 m033
select geography::Parse('LINESTRING(-122.36 47.60, -122.30 47.65)').STArea();
go

-- ## spatial 249 m034
select geography::Point(47.6062, -122.3321, 4326).STArea();
go

-- ## spatial 250 m035
select geography::Point(47.6062, -122.3321, 4326).STLength();
go

-- ## spatial 251 m036
select geography::Parse('POLYGON((0 0, 1 0, 1 1, 0 1, 0 0))').STArea();
go

-- ## spatial 252 m037
select geography::Parse('POLYGON((0 0, 1 0, 1 1, 0 1, 0 0))', 4326).STArea();
go

-- ## spatial 253 m038
select geography::STGeomFromText('POLYGON((0 0, 1 0, 1 1, 0 1, 0 0))', 4269).STArea();
go

-- ## spatial 254 m039
select geography::STGeomFromText('POLYGON((0 0, 1 0, 1 1, 0 1, 0 0))', 104001).STArea();
go

-- ## spatial 255 m040
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STContains(geometry::Point(5, 5, 0));
go

-- ## spatial 256 m041
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STContains(geometry::Point(10, 5, 0));
go

-- ## spatial 257 m042
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STContains(geometry::Point(15, 5, 0));
go

-- ## spatial 258 m043
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 4 2, 4 4, 2 4, 2 2))').STContains(geometry::Point(3, 3, 0));
go

-- ## spatial 259 m044
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIntersects(geometry::Point(10, 5, 0));
go

-- ## spatial 260 m045
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIntersects(geometry::Parse('LINESTRING(0 0, 3 4, 6 0)'));
go

-- ## spatial 261 m046
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STWithin(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))'));
go

-- ## spatial 262 m047
select geometry::Point(5, 5, 0).STWithin(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))'));
go

-- ## spatial 263 m048
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STTouches(geometry::Point(10, 5, 0));
go

-- ## spatial 264 m049
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STOverlaps(geometry::Parse('LINESTRING(0 0, 3 4, 6 0)'));
go

-- ## spatial 265 m050
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STCrosses(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))'));
go

-- ## spatial 266 m051
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STEquals(geometry::Parse('POLYGON((10 10, 0 10, 0 0, 10 0, 10 10))'));
go

-- ## spatial 267 m052
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STDisjoint(geometry::Point(15, 5, 0));
go

-- ## spatial 268 m053
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STContains(geometry::Point(5, 5, 1));
go

-- ## spatial 269 m054
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIntersects(null);
go

-- ## spatial 270 m055
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STRelate(geometry::Point(5, 5, 0), 'T*F**F***');
go

-- ## spatial 271 m056
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STRelate(geometry::Point(5, 5, 0), 'bad');
go

-- ## spatial 272 m057
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STContains(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 273 m058
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STIntersects(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 274 m059
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STIntersects(geography::Parse('LINESTRING(-122.36 47.60, -122.30 47.65)'));
go

-- ## spatial 275 m060
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STContains(geography::Point(47.62, -122.33, 4326));
go

-- ## spatial 276 m061
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STWithin(geography::Parse('FULLGLOBE'));
go

-- ## spatial 277 m062
select geography::Point(47.6062, -122.3321, 4326).STIntersects(geography::Point(40.7128, -74.0060, 4326));
go

-- ## spatial 278 m063
select geography::Point(47.6062, -122.3321, 4326).STEquals(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 279 m064
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STOverlaps(geography::Parse('LINESTRING(-122.36 47.60, -122.30 47.65)'));
go

-- ## spatial 280 m065
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STTouches(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 281 m066
select geometry::Point(0, 0, 0).STBuffer(1).STArea();
go

-- ## spatial 282 m067
select geometry::Point(0, 0, 0).STBuffer(1).STNumPoints();
go

-- ## spatial 283 m068
select geometry::Point(0, 0, 0).STBuffer(0).STAsText();
go

-- ## spatial 284 m069
select geometry::Point(0, 0, 0).STBuffer(-1).STAsText();
go

-- ## spatial 285 m070
select geometry::Point(0, 0, 0).STBuffer(null).STAsText();
go

-- ## spatial 286 m071
select geometry::Point(0, 0, 0).BufferWithTolerance(1, 0.1, 0).STNumPoints();
go

-- ## spatial 287 m072
select geography::Point(47.6062, -122.3321, 4326).STBuffer(1000).STArea();
go

-- ## spatial 288 m073
select geography::Point(47.6062, -122.3321, 4326).STBuffer(1000).STNumPoints();
go

-- ## spatial 289 m074
select geography::Point(47.6062, -122.3321, 4326).STBuffer(0).STAsText();
go

-- ## spatial 290 m075
select geography::Point(47.6062, -122.3321, 4326).STBuffer(-5).STAsText();
go

-- ## spatial 291 m076
select geography::Point(47.6062, -122.3321, 4326).STBuffer(1000).STContains(geography::Point(47.6070, -122.3321, 4326));
go

-- ## spatial 292 m077
select geography::Point(47.6062, -122.3321, 4326).STBuffer(1000).STContains(geography::Point(40.7128, -74.0060, 4326));
go

-- ## spatial 293 m078
select geography::Point(47.6062, -122.3321, 4326).STBuffer(100).STIntersects(geography::Point(47.6062, -122.3330, 4326));
go

-- ## spatial 294 m079
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STBuffer(1).STArea();
go

-- ## spatial 295 m080
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STBuffer(1).STArea();
go

-- ## spatial 296 m081
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STEnvelope().STAsText();
go

-- ## spatial 297 m082
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STEnvelope().STAsText();
go

-- ## spatial 298 m083
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STCentroid().STAsText();
go

-- ## spatial 299 m084
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STPointOnSurface().STAsText();
go

-- ## spatial 300 m085
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STBoundary().STAsText();
go

-- ## spatial 301 m086
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STExteriorRing().STAsText();
go

-- ## spatial 302 m087
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 4 2, 4 4, 2 4, 2 2))').STInteriorRingN(1).STAsText();
go

-- ## spatial 303 m088
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0), (2 2, 4 2, 4 4, 2 4, 2 2))').STNumInteriorRing();
go

-- ## spatial 304 m089
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STNumPoints();
go

-- ## spatial 305 m090
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STGeometryType();
go

-- ## spatial 306 m091
select geography::Point(47.6062, -122.3321, 4326).STGeometryType();
go

-- ## spatial 307 m092
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STDimension();
go

-- ## spatial 308 m093
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STDimension();
go

-- ## spatial 309 m094
select geography::Point(47.6062, -122.3321, 4326).STDimension();
go

-- ## spatial 310 m095
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STStartPoint().STAsText();
go

-- ## spatial 311 m096
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STEndPoint().STAsText();
go

-- ## spatial 312 m097
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STPointN(2).STAsText();
go

-- ## spatial 313 m098
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STPointN(0).STAsText();
go

-- ## spatial 314 m099
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STPointN(9).STAsText();
go

-- ## spatial 315 m100
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STIsClosed();
go

-- ## spatial 316 m101
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIsClosed();
go

-- ## spatial 317 m102
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').STIsSimple();
go

-- ## spatial 318 m103
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIsEmpty();
go

-- ## spatial 319 m104
select geometry::Parse('POINT EMPTY').STIsEmpty();
go

-- ## spatial 320 m105
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIsValid();
go

-- ## spatial 321 m106
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STUnion(geometry::Parse('POLYGON((5 5, 15 5, 15 15, 5 15, 5 5))')).STArea();
go

-- ## spatial 322 m107
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIntersection(geometry::Parse('POLYGON((5 5, 15 5, 15 15, 5 15, 5 5))')).STAsText();
go

-- ## spatial 323 m108
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STDifference(geometry::Parse('POLYGON((5 5, 15 5, 15 15, 5 15, 5 5))')).STArea();
go

-- ## spatial 324 m109
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STSymDifference(geometry::Parse('POLYGON((5 5, 15 5, 15 15, 5 15, 5 5))')).STArea();
go

-- ## spatial 325 m110
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STConvexHull().STAsText();
go

-- ## spatial 326 m111
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STUnion(geometry::Point(1, 1, 1));
go

-- ## spatial 327 m112
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIntersection(null);
go

-- ## spatial 328 m113
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STUnion(geography::Point(47.6062, -122.3321, 4326)).STGeometryType();
go

-- ## spatial 329 m114
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STIntersection(geography::Parse('LINESTRING(-122.36 47.60, -122.30 47.65)')).STGeometryType();
go

-- ## spatial 330 m115
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').STConvexHull().STGeometryType();
go

-- ## spatial 331 m116
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').EnvelopeCenter().STGeometryType();
go

-- ## spatial 332 m117
select geography::Point(47.6062, -122.3321, 4326).NumRings();
go

-- ## spatial 333 m118
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').NumRings();
go

-- ## spatial 334 m119
select geography::Parse('POLYGON((-122.36 47.60, -122.30 47.60, -122.30 47.65, -122.36 47.65, -122.36 47.60))').RingN(1).STGeometryType();
go

-- ## spatial 335 m120
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STSrid;
go

-- ## spatial 336 m121
select geography::Point(47.6062, -122.3321, 4326).STSrid;
go

-- ## spatial 337 m122
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').InstanceOf('Polygon');
go

-- ## spatial 338 m123
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').InstanceOf('Surface');
go

-- ## spatial 339 m124
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').InstanceOf('Curve');
go

-- ## spatial 340 m125
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').InstanceOf('nope');
go

-- ## spatial 341 m126
select geography::Point(47.6062, -122.3321, 4326).InstanceOf('Point');
go

-- ## spatial 342 m127
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').Reduce(1).STAsText();
go

-- ## spatial 343 m128
select geometry::Parse('LINESTRING(0 0, 3 4, 6 0)').Reduce(10).STAsText();
go

-- ## spatial 344 m129
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STAsText();
go

-- ## spatial 345 m130
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').AsTextZM();
go

-- ## spatial 346 m131
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').ToString();
go

-- ## spatial 347 m132
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STX;
go

-- ## spatial 348 m133
select geography::Point(47.6062, -122.3321, 4326).STX;
go

-- ## spatial 349 m134
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').Lat;
go

-- ## spatial 350 m135
select geography::Point(47.6062, -122.3321, 4326).Lat();
go

-- ## spatial 351 m136
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STArea;
go

-- ## spatial 352 m137
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STNoSuch();
go

-- ## spatial 353 m138
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').HasZ;
go

-- ## spatial 354 m139
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').HasM;
go

-- ## spatial 355 m140
select geography::Point(47.6062, -122.3321, 4326).IsNull;
go

-- ## spatial 356 m141
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STGeometryN(1).STAsText();
go

-- ## spatial 357 m142
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STNumGeometries();
go

-- ## spatial 358 m143
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').MakeValid().STAsText();
go

-- ## spatial 359 m144
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').MakeValid().STAsText();
go

-- ## spatial 360 m145
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').MakeValid().STArea();
go

-- ## spatial 361 m146
select geometry::Parse('LINESTRING(0 0, 1 1, 0 0)').MakeValid().STAsText();
go

-- ## spatial 362 m147
select geometry::Parse('LINESTRING(0 0, 0 0)').MakeValid().STAsText();
go

-- ## spatial 363 m149
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').STCentroid();
go

-- ## spatial 364 m150
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').STBuffer(1);
go

-- ## spatial 365 m151
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').STIntersects(geometry::Point(1, 1, 0));
go

-- ## spatial 366 m152
select geometry::Parse('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))').IsValidDetailed();
go

-- ## spatial 367 m153
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').IsValidDetailed();
go

-- ## spatial 368 m154
select geography::Parse('POLYGON((0 0, 10 10, 10 0, 0 10, 0 0))').STIsValid();
go

-- ## spatial 369 m155
select geography::Parse('POLYGON((0 0, 10 10, 10 0, 0 10, 0 0))').MakeValid().STArea();
go

-- ## spatial 370 m156
select geography::Parse('POLYGON((0 0, 10 10, 10 0, 0 10, 0 0))').STArea();
go

-- ## spatial 371 m157
select geography::Parse('LINESTRING(0 0, 1 1, 0 0)').STIsValid();
go

-- ## spatial 372 m158
select geography::Parse('LINESTRING(0 0, 1 1, 0 0)').STLength();
go

-- ## spatial 373 m159
select geography::Parse('POLYGON((0 0, 1 0, 1 1, 0 1, 0 0), (0 0, 1 0, 1 1, 0 1, 0 0))').STIsValid();
go

-- ## spatial 374 m160
select geography::STGeomFromText('POLYGON((0 0, 10 10, 10 0, 0 10, 0 0))', 4326);
go

-- ## spatial 375 m161
select geography::Parse('POLYGON((0 0, 0 0, 0 0, 0 0))');
go

-- ## spatial 376 m162
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STIntersects(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 377 m163
select geography::Point(47.6062, -122.3321, 4326).STIntersects(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))'));
go

-- ## spatial 378 m164
select geography::Point(0, 0, 4326).STUnion(geography::Point(0, 0, 4269));
go

-- ## spatial 379 m165
select geometry::Point(0, 0, 0).STUnion(geometry::Point(1, 1, 3857)).STAsText();
go

-- ## spatial 380 m166
select geometry::Point(0, 0, 0).STEquals(geometry::Point(0, 0, 3857));
go

-- ## spatial 381 m167
select geometry::Point(0, 0, 0).STDistance(geometry::Point(0, 0, 3857));
go

-- ## spatial 382 m168
select geography::Point(47.6062, -122.3321, 4326).STDistance(geography::Point(40.7128, -74.0060, 4326)) / 1000;
go

-- ## spatial 383 m169
select round(geography::Point(47.6062, -122.3321, 4326).STDistance(geography::Point(40.7128, -74.0060, 4326)), 0);
go

-- ## spatial 384 m170
select cast(geography::Point(47.6062, -122.3321, 4326).STDistance(geography::Point(40.7128, -74.0060, 4326)) as int);
go

-- ## spatial 385 m171
select geography::Point(47.6062, -122.3321, 4326).ShortestLineTo(geography::Point(40.7128, -74.0060, 4326)).STLength();
go

-- ## spatial 386 m172
select geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').ShortestLineTo(geometry::Point(15, 5, 0)).STAsText();
go

-- ## spatial 387 t00
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, name from dbo.places where loc.STDistance(geography::Point(47.6062, -122.3321, 4326)) < 300000 order by id;
go

-- ## spatial 388 t01
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select top 2 id from dbo.places where loc is not null order by loc.STDistance(geography::Point(47.6062, -122.3321, 4326));
go

-- ## spatial 389 t02
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, cast(round(loc.STDistance(geography::Point(47.6062, -122.3321, 4326)) / 1000, 0) as int) km from dbo.places order by id;
go

-- ## spatial 390 t03
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where shape.STWithin(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))')) = 1 order by id;
go

-- ## spatial 391 t04
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))').STContains(shape) = 1 order by id;
go

-- ## spatial 392 t05
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, loc.Lat, loc.Long from dbo.places order by id;
go

-- ## spatial 393 t06
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, loc.STAsText(), shape.ToString() from dbo.places order by id;
go

-- ## spatial 394 t07
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, loc from dbo.places where id = 1;
go

-- ## spatial 395 t08
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select * from dbo.places where id = 2;
go

-- ## spatial 396 t09
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
update dbo.places set loc = geography::Point(0, 0, 4326) where id = 5; select loc.STAsText() from dbo.places where id = 5;
go

-- ## spatial 397 t10
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
update dbo.places set shape.STSrid = 3857 where id = 1; select shape.STSrid from dbo.places where id = 1;
go

-- ## spatial 398 t11
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
update dbo.places set loc = 'POINT(1 2)' where id = 5; select loc.STAsText() from dbo.places where id = 5;
go

-- ## spatial 399 t12
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
update dbo.places set loc = 'POINT(1 200)' where id = 5;
go

-- ## spatial 400 t13
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
insert dbo.places (id, loc) values (6, 'LINESTRING(0 0, 1 1)'); select loc.STGeometryType() from dbo.places where id = 6;
go

-- ## spatial 401 t14
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
insert dbo.places (id, loc) values (6, geometry::Point(1, 1, 0));
go

-- ## spatial 402 t15
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
insert dbo.places (id, shape) values (6, 'POLYGON((0 0, 1 1, 1 0, 0 1, 0 0))'); select shape.STIsValid() from dbo.places where id = 6;
go

-- ## spatial 403 t16
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geography::UnionAggregate(loc).STNumGeometries() from dbo.places;
go

-- ## spatial 404 t17
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geography::EnvelopeAggregate(loc).STGeometryType() from dbo.places;
go

-- ## spatial 405 t18
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geography::CollectionAggregate(loc).STNumGeometries() from dbo.places;
go

-- ## spatial 406 t19
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geometry::UnionAggregate(shape).STAsText() from dbo.places;
go

-- ## spatial 407 t20
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geometry::EnvelopeAggregate(shape).STAsText() from dbo.places;
go

-- ## spatial 408 t21
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geometry::ConvexHullAggregate(shape).STAsText() from dbo.places;
go

-- ## spatial 409 t22
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geometry::CollectionAggregate(shape).STAsText() from dbo.places where id < 3;
go

-- ## spatial 410 t23
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select geometry::UnionAggregate(shape).STAsText() from dbo.places where id > 100;
go

-- ## spatial 411 t24
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select a.id, b.id from dbo.places a join dbo.places b on a.loc.STDistance(b.loc) < 300000 and a.id < b.id order by 1, 2;
go

-- ## spatial 412 t25
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places order by loc;
go

-- ## spatial 413 t26
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select loc, count(*) from dbo.places group by loc;
go

-- ## spatial 414 t27
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where loc = geography::Point(47.6062, -122.3321, 4326);
go

-- ## spatial 415 t28
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where loc.STEquals(geography::Point(47.6062, -122.3321, 4326)) = 1;
go

-- ## spatial 416 t29
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where loc.STDistance(geography::Point(47.6062, -122.3321, 4269)) < 1 order by id;
go

-- ## spatial 417 t30
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where shape.STDistance(geometry::Point(1, 1, 1)) is null order by id;
go

-- ## spatial 418 t31
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, loc.STBuffer(10).STIntersects(geography::Point(47.6062, -122.3321, 4326)) from dbo.places where id < 3 order by id;
go

-- ## spatial 419 t32
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select name from dbo.places p cross apply (select p.loc.STDistance(geography::Point(51.5, 0, 4326)) d) x where x.d < 50000;
go

-- ## spatial 420 t33
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, shape.STX, shape.STY from dbo.places where shape.STX > 4 order by id;
go

-- ## spatial 421 t34
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
create index ix on dbo.places (loc);
go

-- ## spatial 422 t35
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
alter table dbo.places add constraint uq unique (shape);
go

-- ## spatial 423 t36
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
alter table dbo.places add constraint ck check (loc.Lat > 0); select 1;
go

-- ## spatial 424 t37
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
alter table dbo.places add constraint ck check (loc.Lat > 0); insert dbo.places (id, loc) values (7, geography::Point(-10, 0, 4326));
go

-- ## spatial 425 t38
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
alter table dbo.places add lat as loc.Lat; select id, lat from dbo.places order by id;
go

-- ## spatial 426 t39
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
alter table dbo.places add lat as loc.Lat persisted;
go

-- ## spatial 427 t40
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
alter table dbo.places add wkt as shape.STAsText() persisted; select wkt from dbo.places where id = 1;
go

-- ## spatial 428 t41
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
alter table dbo.places add d as loc.STDistance(geography::Point(0, 0, 4326)); select id from dbo.places where d is not null order by id;
go

-- ## spatial 429 t42
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select cast(loc as varchar(100)) from dbo.places where id = 1;
go

-- ## spatial 430 t43
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select loc.STAsText() into #x from dbo.places; select count(*) from #x;
go

-- ## spatial 431 t44
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select loc into #x from dbo.places; select name, type_name(user_type_id) from tempdb.sys.columns where object_id = object_id('tempdb..#x');
go

-- ## spatial 432 t45
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
declare @t table (g geography); insert @t select loc from dbo.places; select count(g) from @t;
go

-- ## spatial 433 t46
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where loc.STIntersects(geography::Parse('POLYGON((-125 45, -120 45, -120 49, -125 49, -125 45))')) = 1 order by id;
go

-- ## spatial 434 t47
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where loc.STIntersects(geography::Parse('POLYGON((-125 45, -125 49, -120 49, -120 45, -125 45))')) = 1 order by id;
go

-- ## spatial 435 t48
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where loc.Filter(geography::Point(47.6062, -122.3321, 4326).STBuffer(1000)) = 1 order by id;
go

-- ## spatial 436 t49
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id from dbo.places where shape.Filter(geometry::Parse('POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))')) = 1 order by id;
go

-- ## spatial 437 t50
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
delete dbo.places where loc.Lat > 50; select count(*) from dbo.places;
go

-- ## spatial 438 t51
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
merge dbo.places t using (select 9 id, geography::Point(1, 1, 4326) g) s on t.id = s.id when not matched then insert (id, loc) values (s.id, s.g); select loc.STAsText() from dbo.places where id = 9;
go

-- ## spatial 439 t52
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select id, loc.STAsText() from dbo.places for json path;
go

-- ## spatial 440 t53
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
exec sp_describe_first_result_set N'select loc, shape, loc.Lat lat, shape.STAsText() w from dbo.places';
go

-- ## spatial 441 t54
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
select column_name, data_type, character_maximum_length from information_schema.columns where table_name = 'places' order by ordinal_position;
go

-- ## spatial 442 t55
create table dbo.places (id int not null constraint pk_places primary key, name nvarchar(50), loc geography, shape geometry);
insert dbo.places values (1, N'Seattle', geography::Point(47.6062, -122.3321, 4326), geometry::Point(1, 1, 0)),
(2, N'New York', geography::Point(40.7128, -74.0060, 4326), geometry::Point(5, 5, 0)),
(3, N'London', geography::Point(51.5074, -0.1278, 4326), geometry::Point(20, 20, 0)),
(4, N'Portland', geography::Point(45.5152, -122.6784, 4326), geometry::Point(9, 9, 0)),
(5, N'Nowhere', null, null);
go
exec sp_columns 'places';
go

-- ## spatial 443 v00
declare @g geometry = 'POINT(1 2)'; select @g.STAsText(), @g.STSrid;
go

-- ## spatial 444 v01
declare @g geography = 'POINT(1 2)'; select @g.Lat, @g.Long, @g.STSrid;
go

-- ## spatial 445 v02
declare @g geography = 'POINT(1 2)'; set @g.STSrid = 4269; select @g.STSrid;
go

-- ## spatial 446 v03
declare @g geography = 'POINT(1 2)'; set @g.STSrid = 0; select @g.STSrid;
go

-- ## spatial 447 v04
declare @g geography = 'POINT(1 2)'; set @g.STSrid = 1234; select @g.STSrid;
go

-- ## spatial 448 v05
declare @g geometry = 'POINT(1 2)'; set @g.STSrid = 4326; select @g.STSrid;
go

-- ## spatial 449 v06
declare @g geometry = 'POINT(1 2)'; set @g.STSrid = -1;
go

-- ## spatial 450 v07
declare @g geometry = 'POINT(1 2)'; set @g.STX = 5;
go

-- ## spatial 451 v08
declare @g geometry; set @g.STSrid = 1; select @g;
go

-- ## spatial 452 v09
declare @g geometry = 'POINT(1 2)'; select @g.STBuffer(1).STArea() a;
go

-- ## spatial 453 v10
declare @g geometry = 'nope';
go

-- ## spatial 454 v11
declare @g geography = 'POINT(0 100)';
go

-- ## spatial 455 v12
declare @g geography = geometry::Point(1, 2, 0);
go

-- ## spatial 456 v13
declare @g geometry = geography::Point(1, 2, 4326);
go

-- ## spatial 457 v14
declare @g geometry = 0x00000000010C000000000000F03F0000000000000040; select @g.STAsText();
go

-- ## spatial 458 v15
declare @g geography = geography::Point(1, 2, 4326); select @g = @g;
go

-- ## spatial 459 v16
declare @g geography = geography::Point(1, 2, 4326); select case when @g is null then 0 else 1 end;
go

-- ## spatial 460 v17
declare @a geometry = 'POINT(1 2)', @b geometry = 'POINT(1 2)'; select @a.STEquals(@b);
go

-- ## spatial 461 v18
declare @a geometry = 'POINT(1 2)'; select @a.STAsText() + 'x';
go

-- ## spatial 462 v19
declare @a geometry = 'POINT(1 2)'; select datalength(@a), len(@a.ToString());
go

-- ## spatial 463 v20
declare @a geography = 'POINT(1 2)'; select datalength(@a);
go

-- ## spatial 464 v21
declare @a geometry = 'LINESTRING(0 0, 1 1)'; select datalength(@a);
go

-- ## spatial 465 v22
declare @a geometry = 'POINT(1 2 3)'; select datalength(@a), @a.Z;
go

-- ## spatial 466 v23
select geometry::Point(1, 2, 0) union all select geometry::Point(1, 2, 0);
go

-- ## spatial 467 v24
select distinct g from (values (geometry::Point(1, 2, 0))) v(g);
go

-- ## spatial 468 v25
select g.STAsText() from (values (geometry::Point(1, 2, 0)), (null)) v(g) order by g;
go

-- ## spatial 469 v26
select count(*) from (values (geometry::Point(1, 2, 0))) v(g) group by g;
go

-- ## spatial 470 v27
select max(g) from (values (geometry::Point(1, 2, 0))) v(g);
go

-- ## spatial 471 v28
select geometry::Point(1, 2, 0) = geometry::Point(1, 2, 0);
go

-- ## spatial 472 v29
select iif(geometry::Point(1, 2, 0).STEquals(geometry::Point(1, 2, 0)) = 1, 'y', 'n');
go

-- ## spatial 473 v30
select isnull(cast(null as geometry), geometry::Point(1, 2, 0)).STAsText();
go

-- ## spatial 474 v31
select coalesce(cast(null as geography), geography::Point(1, 2, 4326)).STAsText();
go

-- ## spatial 475 v32
select case when 1 = 1 then geometry::Point(1, 2, 0) end.STAsText();
go

-- ## spatial 476 v33
select (case when 1 = 1 then geometry::Point(1, 2, 0) end).STAsText();
go

-- ## spatial 477 v34
select sql_variant_property(geometry::Point(1, 2, 0), 'BaseType');
go

-- ## spatial 478 v35
select cast(geometry::Point(1, 2, 0) as sql_variant);
go

-- ## spatial 479 v36
select geometry::Point(1, 2, 0) for json path;
go

-- ## spatial 480 v37
select geometry::Point(1, 2, 0).STAsText() g for json path;
go

-- ## spatial 481 v38
select geography::Point(1, 2, 4326) g for xml path;
go

-- ## spatial 482 v39
select g.ToString() from (select geometry::Point(1, 2, 0) g) d;
go

-- ## spatial 483 v40
select d.g.STX from (select geometry::Point(1, 2, 0) g) d;
go

-- ## spatial 484 v41
create table dbo.t (id int, g geometry, h geography);
go
select type_name(system_type_id), type_name(user_type_id), max_length from sys.columns where object_id = object_id('dbo.t') order by column_id;
go
