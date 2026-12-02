# Metro data

## Create an empty database with EF

The current EF baseline creates all Rail tables, indexes, constraints, and views
without application data. Use a new database name when creating an empty copy.

```powershell
$railConnection = 'Server=(LocalDb)\MSSQLLocalDB;Database=Rail_SchemaReference;Trusted_Connection=True;TrustServerCertificate=True;'
dotnet ef database update --project Rail.Api --connection $railConnection
```

## Adopt the baseline on an existing Rail_Live database

1. Create a fresh `Rail_SchemaReference` database on the same SQL Server instance as `Rail_Live`. Run `dotnet ef database update 20261202090000_CurrentRailSchema --project Rail.Api --connection $referenceConnection` with its connection string.
2. Run [AdoptRailLiveEfBaseline.sql](AdoptRailLiveEfBaseline.sql) with `Rail_Live` selected. It adds `app.Holidays` if needed, compares the schema with the reference, and records the EF baseline only if the comparison passes. Existing application rows are preserved. If the comparison fails, the transaction rolls back and the database difference must be reviewed before adoption.
3. Run `dotnet ef database update --project Rail.Api --connection $liveConnection` for subsequent migrations.

## Change the schema

After changing the EF model, scaffold a migration with `dotnet ef migrations add <Name> --project Rail.Api` and apply it with `dotnet ef database update`. EF scaffolds migrations by comparing the model with its snapshot. Changes to SQL views and tables marked `ExcludeFromMigrations` go in explicit migration SQL.

## Compare and replace RailData

These requests require a Rail administrator bearer token. They resolve the current `master` commit of [RailData](https://github.com/Pargar-Studio/RailData) and use its JSON files with physical tables in the target's `Metro` schema. Set `ConnectionStrings__RailDataComparison` to choose the target connection. Otherwise the API uses `DefaultConnection2` when present, then `DefaultConnection`. Each report identifies the database and GitHub commit.

- `GET /api/admin/rail-data/schema` checks table filenames, column names, types, nullability, and unique primary keys in the GitHub rows. An empty JSON array provides no rows to validate.
- `GET /api/admin/rail-data/differences?offset=0&limit=50` reports rows only on GitHub, rows only in SQL Server, and changed columns on shared primary keys. Counts cover all comparable tables, while the detail list is paged and `limit` is capped at 200. The report identifies incompatible tables it skipped. Use the commit in the response to tell whether GitHub changed between pages.
- `POST /api/admin/rail-data/replace` validates the complete GitHub snapshot and replaces the target's `Metro` rows in one transaction, preserving IDs and leaving database-only rows out of the result. The response includes before and after counts. If the tables already match, the request reports `changed: false`. A schema mismatch or a reference to a removed station or line yields a conflict and rolls back the replacement.

The two GET requests are read-only. GitHub bit values such as `"0"` and `"1"` and SQL bit values compare by their Boolean value. Coordinate comparison also recognizes the exact single-precision representation used by the GitHub export.

## Storage conventions

- Stations and routes have integer keys. Web URLs and legacy text-shaped API fields use the decimal form of those keys. The app fetches a new network and timetable snapshot when moving from the old slug format. The app derives station operation from its line memberships and track segment availability from stored geometry points.
- Schedule groups identify the route, direction, terminal, and stopping pattern. The first ordered stop supplies the origin. Trips store departures and an integer day type ID. `TimeDistance` stores the travel seconds to the next call for each group and day type. `TravelTimeRules` adds the Line 5 exceptions when the next train from the same origin through the same service pattern is express.
- An origin arrival is 30 seconds before departure. Intermediate stops depart 30 seconds after arrival. Terminal stops have no departure. The timetable SQL views calculate these times in Tehran local time and retain the service-day offsets across midnight.
- The day-type table controls which schedules are enabled. The app uses the runtime holiday lookup where needed.
- Station amenities hold nullable Boolean availability. Entrance escalators are described toward the street and toward the station. Boarding positions give the carriage and door from the front of the train and reference a train configuration that identifies the route and direction. A boarding destination with no target configuration leads toward the station entrance.
- Route prices are stored in whole Iranian rials. Service alerts and user favorites live in the `app` schema. Favorites are deleted when their account is deleted.
