# Metro data

Use the explicitly selected database when running migrations. For the local `Rail5` database:

```powershell
$railConnection = 'Server=(LocalDb)\MSSQLLocalDB;Database=Rail5;Trusted_Connection=True;TrustServerCertificate=True;'
dotnet ef database update --project Rail.Api --connection $railConnection
```

To seed a **fresh** local database from the older `Metro` database, first migrate it to `20261126123309_MoveNoticesToAppSchema`, run `ImportLegacyMetro.sql` against the target, then apply the remaining migrations. The import script targets the legacy tables. Both databases must be on the same SQL Server instance. Take a backup before converting an existing database. Restoring that backup is the rollback path for the Metro reconstruction.

## Empty main-server database

Apply [CreateRailLiveSchema.sql](CreateRailLiveSchema.sql) when provisioning an empty `Rail_Live` database. The script checks the database name, creates the application tables, constraints, indexes, and views in a transaction, and leaves the tables empty. This schema-only baseline leaves out EF migration history. Use separately reviewed schema-only scripts for later changes to this database. The historical EF migrations above are for the local conversion and include data changes.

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
