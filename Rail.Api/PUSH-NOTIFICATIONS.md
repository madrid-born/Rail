# Android push notifications

In **پنل ادمین → اعلان پوش**, an admin can enter a title and message and confirm sending to Android devices. Rail subscribes each configured Android installation automatically when opened. Android controls whether notifications are displayed, including when the rider is signed out. On Android 13 and later, Rail requests permission on first launch when needed. Riders can change permission in Android's app notification settings. Tapping a notification opens Rail.

Rail sends through Firebase Cloud Messaging (FCM) HTTP v1. Firebase distributes the message to the Android topic `rail-announcements-android`. The API returns Firebase's acceptance and message ID. Individual device delivery depends on Firebase, Google Play services, Android notification permission, and connection availability.

## Configure Firebase

1. In your Firebase project, enable the Firebase Cloud Messaging API and register an Android app with package name `com.companyname.rail.maui`.
2. Download that Android app's `google-services.json` and place it in `Rail.Maui` before building Android. You can supply another path using the MSBuild property `RailGoogleServicesJson`. Android builds without the file omit push support. Keep this client configuration separate from the API's service account key.
3. Give an API service account `cloudmessaging.messages.create` permission on the same Firebase project. Mount its service account JSON outside the repository and set these variables for the API process:

   ```text
   PushNotifications__FirebaseProjectId=your-firebase-project-id
   GOOGLE_APPLICATION_CREDENTIALS=/secrets/rail-firebase-service-account.json
   ```

4. Restart the API, install and open the rebuilt Android app on a test device with Google Play services, and allow notifications if Android prompts. In an isolated test Firebase project, put the app in the background and send a test notification from the admin panel.

## API

When publishing from a checkout containing `Rail.Resource/Notification/rail-515610-6463b44d02d9.json`, the API publish includes it as `Notification/rail-515610-6463b44d02d9.json`. Restrict access to that publish output and set `GOOGLE_APPLICATION_CREDENTIALS` to the file's absolute path on the deployed machine. If the service's working directory is the publish directory, the relative path `Notification/rail-515610-6463b44d02d9.json` also works.

- `GET /api/admin/push-notifications/status` returns whether the server has a project ID and credential file configured.
- `POST /api/admin/push-notifications` takes `title` (up to 80 characters) and `message` (up to 240 characters). Both endpoints require the Rail `Admin` role. A successful send returns HTTP 202 and a provider message ID.

Windows, iOS, Mac Catalyst, and browser builds currently use the existing in-app notices for announcements. Android push does not require sending rider identities or device tokens to the Rail API.
