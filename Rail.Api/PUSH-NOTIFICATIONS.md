# Rail push notifications

In **پنل ادمین → اعلان پوش**, an admin chooses Android or iPhone, enters a title and message, and confirms the send. Rail subscribes configured installations when opened, including when the rider is signed out. The operating system controls notification permissions. Tapping a notification opens Rail.

Rail sends through Firebase Cloud Messaging (FCM) HTTP v1. Android uses the topic `rail-announcements-android` and iPhone uses `rail-announcements-ios`. The API returns Firebase's acceptance and message ID. Individual delivery depends on topic registration, device notification permissions and availability, and the platform's push service.

## Android setup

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

- `GET /api/admin/push-notifications/status` reports the API credential configuration and whether this API version supports iPhone sends. It does not verify APNs credentials or device enrollment.
- `POST /api/admin/push-notifications` takes `title` (up to 80 characters), `message` (up to 240 characters), and optional `platform` (`"Android"` by default, or `"Ios"`). Both endpoints require the Rail `Admin` role. A successful send returns HTTP 202 and a provider message ID.

Windows, Mac Catalyst, and browser builds use in-app notices. Android and iOS subscribe directly with Firebase, so the Rail API does not receive rider identities or device tokens for push registration.

## iPhone setup from Windows

1. Sign in to the Apple Developer team with an active Apple Developer Program membership. In **Certificates, Identifiers & Profiles → Identifiers**, register or select an explicit App ID with bundle ID `com.companyname.rail.maui` and enable **Push Notifications**. If the identifier is unavailable to your team, choose an iOS-specific ID and pass that same ID to the iOS build using `-p:ApplicationId=your.bundle.id`. Use it throughout Apple and Firebase setup. Leave the Android package ID as it is. [Apple App ID setup](https://developer.apple.com/help/account/identifiers/register-an-app-id)
2. Open the Firebase project already used for Android and by `PushNotifications__FirebaseProjectId` on the server. For the current Rail deployment that project is `rail-push-f8ba6`. In **Project settings → General → Your apps**, add an iOS app with the exact case-sensitive bundle ID from step 1. Download the resulting `GoogleService-Info.plist` to `Rail.Maui/Platforms/iOS/GoogleService-Info.plist`. Keep the filename as shown. The file is ignored by Git and must be copied to the Mac checkout. Rail bundles it and enables iOS push when it is present. [Firebase Apple app setup](https://firebase.google.com/docs/ios/setup/)
3. In Apple **Certificates, Identifiers & Profiles → Keys**, create an Apple Push Notification service (APNs) key. Enable the **Sandbox** environment for the Debug device test. If the key also supports Production, it can be used for distribution. A production key can also be added separately later. If using a topic-specific key, authorize the Rail bundle ID. Download the `.p8` file and save the **Key ID** and Apple **Team ID**. The key is downloadable once. Keep it in private storage outside the checkout. [Apple APNs key setup](https://developer.apple.com/help/account/keys/create-a-private-key)
4. In Firebase **Project settings → Cloud Messaging**, find the new iOS app under **Apple app configuration**. Upload the APNs key for **Development** (sandbox) with its Key ID and Team ID. Upload a production-capable key for **Production** before testing TestFlight or a production build. The existing API service account and FCM project configuration are reused. The APNs key belongs in Firebase and your private backup. [Firebase Apple push setup](https://firebase.google.com/docs/cloud-messaging/ios/get-started)
5. Deploy the updated Rail API and use an updated admin frontend. For a browser admin session on Windows, run `npm ci` and `npm run dev` from `Rail.WebPages`, with `VITE_API_BASE_URL=https://railapi.kofi.rest` in `Rail.WebPages/.env.local` when targeting the deployed API. Sign in as a Rail admin. **آیفون** appears in the push target selector when the deployed API reports iOS support.

## Build and test on a Mac with an iPhone

1. Open Xcode once and complete its first-run setup. Install the .NET 10 SDK and an iOS MAUI workload using `dotnet workload install maui-ios`. Install Node.js 22.12 or later in a version supported by the frontend. Use an Xcode version supported by the installed .NET for iOS workload and at least Xcode 26.2 for Firebase. Verify `xcodebuild -version`, `dotnet workload list`, `node --version`, and `npm --version`. [Microsoft Xcode compatibility](https://github.com/dotnet/macios/wiki/Release-versions) · [Firebase toolchain requirements](https://firebase.google.com/docs/ios/setup/)
2. Open the updated Rail checkout. Copy the ignored `GoogleService-Info.plist` to `Rail.Maui/Platforms/iOS/GoogleService-Info.plist`. Confirm it exists at that exact path before building. Copy the offline map to `Rail.Resource/Data/tehran-region.pmtiles`. Create `Rail.WebPages/.env.local` with `VITE_API_BASE_URL=https://railapi.kofi.rest`, or the HTTPS URL of a test API accessible from the phone.
3. Add your Apple account in **Xcode → Settings → Accounts** and create an **Apple Development** signing certificate in **Manage Certificates**. Plug in the iPhone and trust the Mac. In **Xcode → Window → Devices and Simulators**, copy the phone's identifier. Enable **Developer Mode** on the device when prompted. [Enable Developer Mode](https://developer.apple.com/documentation/xcode/enabling-developer-mode-on-a-device)
4. Register that iPhone in the Apple Developer portal under **Devices**. In **Profiles**, create an **iOS App Development** provisioning profile for the push-enabled Rail App ID, select the development certificate and the iPhone, then download and open the profile on the Mac. If reusing a profile created before push was enabled, regenerate it. Use the profile name and the certificate identity shown by `security find-identity -v -p codesigning` in the build command. [Apple development provisioning](https://developer.apple.com/help/account/provisioning-profiles/create-a-development-provisioning-profile/)
5. From the repository root on the Mac, replace the three example values and run the command below. The Debug configuration selects the APNs development entitlement. If you used a different iOS bundle ID, append `-p:ApplicationId=your.bundle.id`. [Microsoft iPhone CLI deployment](https://learn.microsoft.com/en-us/dotnet/maui/ios/cli?view=net-maui-10.0)

   ```bash
   dotnet build Rail.Maui/Rail.Maui.csproj -t:Run -f net10.0-ios -c Debug \
     -p:TargetFrameworks=net10.0-ios -p:EnableAppleTargets=true -r ios-arm64 \
     -p:CodesignKey="Apple Development: Your Name (YOUR_TEAM_ID)" \
     -p:CodesignProvision="Your Rail Development Profile" \
     -p:_DeviceName=YOUR_IPHONE_UDID
   ```

6. Open Rail on the iPhone and tap **Allow** when iOS asks about notifications. Leave it open briefly for Firebase to register the installation. Then put it in the background. From the admin panel on Windows, select **آیفون**, send a distinct test title and body, check the Rail icon and message in Notification Center, and tap the notification to reopen Rail. Send a second test while Rail is open to check foreground presentation. The button sends to all subscribed iPhones in the selected Firebase project. Use a separate Firebase project and matching test API if you need an isolated audience.
7. If Firebase accepts the send and the iPhone receives nothing, first check **Settings → Notifications → Rail**, Focus, and network access. Verify that the app plist and API use the same Firebase project, the signed Debug app has `aps-environment=development`, and the key was uploaded for Development in the correct Firebase iOS app. Check the Mac's device console for Rail APNs registration or iOS topic subscription errors. Reopen Rail after correcting the setup so it can retry. [Apple push entitlement](https://developer.apple.com/documentation/bundleresources/entitlements/aps-environment)
