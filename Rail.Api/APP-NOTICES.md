# App notices API

Apply the EF Core migrations to the API database before deploying these endpoints. They place `Notices`, `NoticeRecipients`, and `NoticeDismissals` in the lowercase `app` schema. If the original notices migration was already applied, the follow-up migration moves the existing tables and preserves their data.

```powershell
dotnet ef database update --project Rail.Api/Rail.Api.csproj --context AppDbContext
```

Use the existing Rail bearer access token. An Identity `Admin` can publish, edit, archive, read, and search for recipients. An Identity `Dashboard` user can read the notice list, details, and totals. Existing accounts receive these permissions when a database operator explicitly grants a role. Refresh the bearer token or sign in again after a role change.

To provision an existing account, run this in the Rail database as a trusted operator with the account's Identity user ID and the desired role. An account can get its own user ID from `GET /api/authentication/me`.

```sql
DECLARE @UserId nvarchar(450) = N'<existing Identity user ID>';
DECLARE @Role nvarchar(256) = N'Admin'; -- Admin or Dashboard
DECLARE @RoleId nvarchar(450);

IF @Role COLLATE Latin1_General_100_BIN2 NOT IN (N'Admin', N'Dashboard')
    THROW 50000, 'Use Admin or Dashboard.', 1;

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM [Identity].[AspNetUsers] WITH (HOLDLOCK) WHERE [Id] = @UserId)
    THROW 50001, 'The user ID does not exist.', 1;

SELECT @RoleId = [Id] FROM [Identity].[AspNetRoles] WITH (UPDLOCK, HOLDLOCK)
WHERE [NormalizedName] = UPPER(@Role COLLATE Latin1_General_100_BIN2);

IF @RoleId IS NULL
BEGIN
    SET @RoleId = CONVERT(nvarchar(36), NEWID());
    INSERT INTO [Identity].[AspNetRoles] ([Id], [Name], [NormalizedName], [ConcurrencyStamp])
    VALUES (@RoleId, @Role, UPPER(@Role COLLATE Latin1_General_100_BIN2), CONVERT(nvarchar(36), NEWID()));
END;

IF NOT EXISTS (SELECT 1 FROM [Identity].[AspNetUserRoles] WITH (UPDLOCK, HOLDLOCK)
               WHERE [UserId] = @UserId AND [RoleId] = @RoleId)
    INSERT INTO [Identity].[AspNetUserRoles] ([UserId], [RoleId]) VALUES (@UserId, @RoleId);

COMMIT;
```

## Endpoints

| Method and path | Access | Behavior |
| --- | --- | --- |
| `POST /api/admin/notices` | Admin | Creates a notice and returns its ID and revision. `enabled: false` saves a draft. |
| `PUT /api/admin/notices/{id}?revision={revision}` | Admin | Replaces the notice settings, including its audience and enabled state, and returns the new revision. |
| `DELETE /api/admin/notices/{id}?revision={revision}` | Admin | Archives the notice and removes it from the app feed. Dashboard history stays available. |
| `GET /api/dashboard/notices` | Admin or Dashboard | Lists notices with optional `status`, `kind`, `search`, `page`, and `pageSize` filters. |
| `GET /api/dashboard/notices/{id}` | Admin or Dashboard | Returns notice settings, target account IDs, and the recorded account dismissal count. |
| `GET /api/dashboard/notices/summary` | Admin or Dashboard | Returns counts for Disabled, Scheduled, Active, Expired, and Archived notices. |
| `GET /api/dashboard/notices/recipients?search={term}` | Admin | Finds accounts by email prefix or exact account ID. The minimum search length is three characters. |
| `GET /api/app/notices?platform=Android&version=1.0` | Guest or signed in | Returns the required update or the prioritized list of eligible notices. |
| `PUT /api/app/notices/{id}/dismissal?platform=Android&version=1.0` | Signed in | Records an account-wide dismissal for an eligible `OncePerAccount` notice. No request body is required. Repeating a recorded dismissal returns `204`. |

On an edit or archive conflict (`409`), fetch the notice again to get its current revision. When using a browser dashboard on a separate origin, add that origin to the API's existing `Cors:AllowedOrigins` configuration.

## Examples

Publish an offer to selected accounts using `POST /api/admin/notices`.

```json
{
  "kind": "Offer",
  "audience": "SelectedUsers",
  "displayRule": "OncePerAccount",
  "targetUserIds": ["<Identity user ID>"],
  "title": "A weekend offer for you",
  "message": "Open the offer to see the details.",
  "actionLabel": "View offer",
  "actionUrl": "https://rail.example/offers/weekend",
  "priority": 20,
  "enabled": true
}
```

Publish an Android minimum supported version using the same endpoint.

```json
{
  "kind": "MandatoryUpdate",
  "audience": "Everyone",
  "platform": "Android",
  "title": "Update required",
  "message": "Update Rail to continue.",
  "targetVersion": "2.3.0",
  "minimumSupportedVersion": "2.1.0",
  "actionUrl": "https://rail.example/update/android",
  "enabled": true
}
```

Updates apply to everyone on one platform. An `OptionalUpdate` supplies a `targetVersion`. A `MandatoryUpdate` also supplies a `minimumSupportedVersion`, which must be at or below the target version. The API compares two to four numeric components and returns versions with four components. Supported platforms are Android, Windows, Ios, and MacCatalyst. Announcements and offers can leave `platform` unset to reach all platforms. Their audiences are Everyone, Guests, SignedIn, and SelectedUsers. Supply `startsAtUtc` and `endsAtUtc` as ISO 8601 timestamps with an offset to schedule a notice. The start is inclusive and the end is exclusive.

## MAUI integration contract

Call the app endpoint on launch and check again after signing in if the launch request ran as a guest. Omit the Authorization header for guests. When a supplied bearer token is rejected, the API returns `401` so the client can refresh its session. Keep the startup request time bounded and allow startup if the API is unavailable.

- If `requiredUpdate` is present, show its update action before the user continues. If several mandatory releases apply, the API returns the one with the highest minimum supported version. This gate is enforced by the app UI.
- Otherwise, take the first eligible entry in `notices` after applying device-local skips. Entries are ordered by descending priority, then by creation time. Track the prompt shown this launch to avoid duplicates after sign-in.
- `EveryLaunch` allows the notice to show again on the next launch. For `OncePerDevice`, store the notice ID locally after displaying it. For `OncePerAccount`, call the dismissal endpoint after the user has seen or declined the notice to suppress it on every device. Editing an existing notice preserves its ID and previous dismissals.
- For `OptionalUpdate`, offer **Update**, **Remind me next time**, and **Skip this version**. The API offers the newest active optional release for the platform. Reminding preserves eligibility for the next launch. Skipping stores the platform and returned `targetVersion` locally and filters matching optional updates. Mandatory updates take precedence over those preferences.
