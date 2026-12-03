# Store submission pack: Google Play and Apple App Store

The answers to give in Play Console and App Store Connect, worked out from the code and
`mobile/assets/legal/privacy_policy.md`. If the app starts collecting something new, update the
privacy policy, `ios/Runner/PrivacyInfo.xcprivacy` and this file in the same change.

Payments for digital items (plans, hiring-post fees) are covered at the end: "In-app billing".
In-app reporting and blocking of user content is tracked in GO_LIVE_PENDING.md.

---

## What the builds already meet

| Requirement | State |
|---|---|
| Android target API | `targetSdk 36` and `compileSdk 36` (Flutter 3.44.5 defaults); `minSdk 24` |
| Android format | App Bundle (.aab), built by `mobile/tools/build-play-bundle.ps1` and signed with the release key in `android/key.properties` |
| 16 KB memory pages (Android 15+) | Flutter 3.44's engine and the plugin libraries in the bundle are 16 KB aligned (checked on the built bundle) |
| Android permissions | INTERNET, CAMERA, coarse and fine location (while in use only), POST_NOTIFICATIONS. No storage, contacts, SMS, call-log or background-location permission. Photos and files come through the system pickers |
| Cleartext traffic | None in release; only the debug and profile builds allow plain HTTP, for a local API |
| Android backup | Off (`allowBackup="false"`): the encrypted sign-in session can't be restored onto another phone |
| iOS minimum | iOS 15.0, the highest plugin minimum (Firebase) |
| iOS usage reasons | Camera, photo library and location while in use, each saying what it's for. No microphone (videos come from the gallery only) |
| iOS privacy manifest | `ios/Runner/PrivacyInfo.xcprivacy`: no tracking, UserDefaults reason CA92.1, collected data as below |
| iOS export compliance | `ITSAppUsesNonExemptEncryption = false` (standard HTTPS only) |
| Account deletion | In the app (Profile → Delete account) and on the web: https://zuno-infinite-service.vercel.app/delete-account.html |
| Sign in with Apple | Not required: Zuno has no third-party sign-in (Google, Facebook and so on), only its own email or mobile sign-in |

---

## Google Play Console

### App content → Privacy policy
https://zuno-infinite-service.vercel.app/privacy.html

### App content → App access
Choose **"All or some functionality is restricted"** and give the reviewers:

1. **Firebase test phone numbers.** These need no SMS, and Google's reviewers can't receive one.
   - Where: Firebase console → Authentication → Sign-in method → Phone → **Phone numbers for testing**.
   - Add, for example: `+91 99999 00001` with code `123456`, and `+91 99999 00002` with code `123456`.
   - Only these numbers skip the real SMS.
2. **Three demo accounts** on the live server, one per role: a customer, a business and a worker.
   - Create them through the normal sign-up using the test numbers above, then fill them with sample listings and one booking.
   - Write each one's sign-in (email or mobile, and password) in the App access form.
   - Note for reviewers: "Sign in with the email or mobile below. If a code is asked for, use 123456."

### App content → Data safety
- **Does the app collect or share user data?** Yes, it collects.
- **Is all data encrypted in transit?** Yes (HTTPS only).
- **Can users ask for their data to be deleted?** Yes: in the app, and through the web link above.
- **Data shared with third parties:** **None.** Razorpay (payments), Google Firebase (the SMS code), the email provider and the hosting companies act for Zuno as service providers. Details a user chooses to show another user (for example a customer's number to the business they book) are user-initiated. Neither counts as "sharing" under Play's rules.

Data collected. All of it is for **app functionality** and **account management**, none is optional unless marked, and none is used for ads or analytics:

| Play category | Data type | Notes |
|---|---|---|
| Personal info | Name | Required |
| Personal info | Email address | Optional (an account needs a mobile; email is optional) |
| Personal info | Phone number | Required (sign-in and the SMS code) |
| Personal info | Address | Delivery and service addresses; a business address |
| Personal info | Other info | Business GST number (optional); documents a job applicant sends, such as an Aadhaar copy or a resume |
| Financial info | Purchase history | Bookings, rent orders, Marketplace orders, plans |
| Financial info | Other financial info | UPI ID or bank account and IFSC for payouts. Card numbers are never seen (Razorpay handles them) |
| Location | Approximate location | The chosen district |
| Location | Precise location | A map pin for a job or an address, and jobs near a worker. Only while allowed |
| Photos and videos | Photos, Videos | Profile, listings, posts, courier receipts |
| Files and docs | Files and docs | Job-application documents |
| Messages | Other in-app messages | Chats between customers, businesses and workers |
| App activity | Other user-generated content | Listings, posts, reviews, ratings, wishlist |
| App info and performance | (none) | No crash or analytics SDK |
| Device or other IDs | (none) | No advertising or device ID is read by Zuno |

### App content → Ads
**No.** Zuno has no ad network or ad SDK. Marketplace "adverts" are posts that businesses write.

### App content → Content rating (IARC questionnaire)
- **Category:** "Shopping" or "Business". Pick the main one, Shopping, since the Marketplace buys and sells goods.
- **Violence, sexual content, profanity, controlled substances:** None in the app itself.
- **Users interact or exchange content:** **Yes.** Users chat, post listings and write reviews.
- **Shares user location with other users:** **Yes, partly.** A business's address and map pin are public on its posts. A user's own location isn't shown to other users.
- **Digital purchases:** **Yes** (business plans and fees), depending on the payment decision in GO_LIVE_PENDING.md.
- **Gambling or simulated gambling:** No.

### App content → Target audience and content
Ages **18 and over** only. The app takes payments and makes contracts for services. Not designed for children.

### App content → Financial features
Zuno **doesn't** offer loans, banking, crypto, insurance or investment. It takes payments for goods and services through Razorpay and pays workers. Choose "Payments: payment processing or transfers between users (via a licensed partner)" if asked, naming Razorpay.

### App content → Government apps, health and news
Not applicable (No).

### Testing before production
- A **personal** developer account created after November 2023 must run a **closed test with at least 12 testers for 14 days in a row** before it can publish to production. Invite testers by email list or Google Group.
- An **organisation** account (D-U-N-S number) doesn't have this rule.

### Store listing

- **App name:** Zuno
- **Short description** (80 characters or fewer):
  > Book local services, rent for your event and shop from businesses near you.
- **Full description:**
  > Zuno brings the local services you need into one app.
  >
  > **Book services.** Find cleaners, plumbers, electricians, painters, caterers and more near you. See prices, photos and reviews, choose a time and book. The business confirms, and you follow the job from start to finish.
  >
  > **Rent for your event.** Chairs, tables, tents, lights, sound and decorations from local rental businesses. See what's free on your dates, book with an advance, and track the order until it's returned.
  >
  > **Shop on the Marketplace.** Buy products from businesses near you, with cash on delivery or online payment, and track your order. Businesses can also post bulk (B2B) lots, food offers and adverts.
  >
  > **For businesses.** List your services, rent items and products, manage bookings and orders, take advances and payments, and build your crew of workers.
  >
  > **For workers.** Find jobs near you, accept work from businesses, and get paid to your UPI or bank account.
  >
  > Your mobile number is confirmed with a one-time code. Payments go through Razorpay. You can delete your account at any time from Profile.
- **Graphics:**

  | Item | Size |
  |---|---|
  | App icon | 512 × 512 PNG, 32-bit (from `assets/brand`) |
  | Feature graphic | 1024 × 500 JPG or PNG |
  | Phone screenshots | 2–8, at least 1080 px on the short side (16:9 or 9:16) |
  | 7-inch and 10-inch tablet screenshots | Optional (recommended if tablets are supported) |

- **Contact details:** a support email (from `legal.json`) and the website.

### Signing
- Turn on **Play App Signing** (default for new apps) and upload the .aab signed with the upload key in `android/key.properties`.
- Then copy Play's **app signing key SHA-1 and SHA-256** (Setup → App signing) into Firebase: Project settings → Zuno Android → Add fingerprint. Without this, the SMS code fails on Play installs.

---

## Apple App Store Connect

Building needs a Mac with Xcode, an Apple Developer account ($99 a year), and these steps:
1. In `mobile/ios`, run `pod install`.
2. In Xcode, set the team and signing for `com.zuno.zuno`.
3. Set the build setting `FIREBASE_IOS_URL_SCHEME` to the iOS app's **Encoded App ID** from Firebase (Project settings → Your apps → iOS app; it looks like `app-1-865548209284-ios-…`).
4. Upload an **APNs key** in Firebase (Project settings → Cloud Messaging), so the SMS check can use a silent push instead of the robot check.
5. Archive and upload.

### App Privacy ("nutrition label")
- **Tracking:** No.
- **Data linked to the user** (purpose: **App Functionality**):
  - Contact info: Name, Email address, Phone number, Physical address
  - Location: Precise location, Coarse location
  - User content: Photos or videos, Other user content (listings, reviews, messages, application documents)
  - Financial info: Other financial info (UPI ID, bank account for payouts)
  - Purchases: Purchase history
  - Identifiers: User ID
- **Not collected:** Health, Browsing history, Search history (not stored), Diagnostics, Usage data, Device ID, Contacts, Sensitive info.
- These match `ios/Runner/PrivacyInfo.xcprivacy`.

### Age rating
- Frequent or intense content of any kind: None.
- **Unrestricted web access:** No.
- **User-generated content:** Yes. This needs reporting and blocking in the app; see GO_LIVE_PENDING.md.
- **Gambling or contests:** No.
- **Expected rating:** 17+ or 18+ because of user-generated content and payments. Choose "Made for ages 18+" if offered.

### App Review information
- Demo accounts: the same three as for Play, with the Firebase test numbers and code 123456.
- **Notes:** "Zuno confirms mobile numbers with a one-time SMS code. The demo accounts use Firebase test numbers, so the code is always 123456. Account deletion: Profile → Delete account."
- Contact: the owner's name, phone and email.

### Export compliance
Answered in Info.plist (`ITSAppUsesNonExemptEncryption = false`): only standard HTTPS.

### Screenshots

| Device | Size |
|---|---|
| iPhone 6.9" | 1320 × 2868 (or 6.7": 1290 × 2796) |
| iPhone 6.5" | 1284 × 2778 (or 1242 × 2688) |
| iPad 13" | 2064 × 2752, only if iPad is supported (it is today: the app allows iPad orientations) |

## In-app billing: plans and hiring-post fees

Both stores require their own billing for digital items bought in their apps. In Zuno those are the
business plans and the hiring-post fees, and later the Phase 2 items (badge, featured listing,
banner promotion, ads). Bookings, rent, Marketplace goods and worker wages are real-world goods and
services, so they stay on Razorpay everywhere.

**Only the store builds use store billing.** It is switched on by `--dart-define=STORE_BILLING=true`,
which `mobile/tools/build-play-bundle.ps1` sets for the Google Play bundle (set it the same way for an
App Store build). Every other build keeps **Razorpay inside the business panel**: the APK shared by
link (built by `deploy.ps1`, which never sets it) and the website. So until Zuno is published in a
store, businesses pay for plans in the app exactly as before.

| Where | Plans and fees are paid with | Price shown |
|---|---|---|
| Website | Razorpay | The Super Admin's price ("Price ₹" on the Prices card) |
| Android app | Google Play Billing | The price set in Play Console |
| iPhone app | Apple In-App Purchase | The price set in App Store Connect |

- One plan works everywhere: whichever channel paid for it, the server records it (channel and store
  transaction id) and the plan runs in the app and on the website.
- The apps never show the website's price and never link to the website for buying. Both stores
  forbid it.
- The website may say "₹749 in the Android and iPhone apps". That text is the "In-app price" column on
  the Prices card.
- Until a store is set up, the app shows "Not available in this app yet" on plans and fees, with no
  buy button and no website mention.
- Each product is a **one-time purchase that adds days**, like a Razorpay payment, so there is no
  auto-renewal to manage:
  - Google: a managed "consumable" in-app product.
  - Apple: a "Non-Renewing Subscription".

### Product ids (already filled in on the Prices card; create exactly these in both stores)

| Item | Product id | Days |
|---|---|---|
| Service, monthly / annual | `zuno.plan.service_monthly` / `zuno.plan.service_annual` | 30 / 365 |
| Rent, monthly / annual | `zuno.plan.rent_monthly` / `zuno.plan.rent_annual` | 30 / 365 |
| Marketplace, monthly / annual | `zuno.plan.marketplace_monthly` / `zuno.plan.marketplace_annual` | 30 / 365 |
| Service + Rent | `zuno.plan.service_rent_monthly` / `zuno.plan.service_rent_annual` | 30 / 365 |
| Service + Marketplace | `zuno.plan.service_marketplace_monthly` / `zuno.plan.service_marketplace_annual` | 30 / 365 |
| Rent + Marketplace | `zuno.plan.rent_marketplace_monthly` / `zuno.plan.rent_marketplace_annual` | 30 / 365 |
| All 3 | `zuno.plan.all3_monthly` / `zuno.plan.all3_annual` | 30 / 365 |
| Hiring post: 1 / 2 / 6 months | `zuno.hiring.30d` / `zuno.hiring.60d` / `zuno.hiring.180d` | 30 / 60 / 180 |

A new plan or hiring option added later needs its product created in both stores, and its id typed on
the Prices card.

### Google Play: owner steps

1. **Create the products.** Play Console → Zuno → Monetize → Products → **In-app products**. Create
   each id above as a managed product, set its price in INR, and activate it. Play needs a first
   upload of the app (internal testing is enough) before products can be created.
2. **Create a service account.**
   - Google Cloud console (the project linked to Play Console) → IAM & Admin → Service accounts →
     create one, e.g. `zuno-billing`.
   - Enable the **Google Play Android Developer API** for that project.
   - Create a **JSON key** for the account and download it. It is a secret: don't paste it in chat or
     commit it.
3. **Give the account access in Play Console.** Users and permissions → Invite new user → the service
   account's email. Grant app access to Zuno with:
   - "View financial data, orders, and cancellation survey responses";
   - "Manage orders and subscriptions".
4. **Set the key on Render.** On zuno-api, add an environment variable `StoreBilling__GooglePlay__ServiceAccountJson`
   whose value is the whole JSON key file. Optional: `StoreBilling__GooglePlay__PackageName`, which
   defaults to `com.zuno.zuno`.
5. **Join the 15% programme.** Play Console → Settings → Developer account → **Service fee**. Enrol in
   the 15% tier.
6. **Refunds** need no extra setup: once a day the server reads Google's refunded or voided purchases
   (last 30 days) and takes back the days they bought.
7. **Test.** Add a **license tester** (Settings → License testing). Their purchases in an internal-test
   build are free and arrive with a test order.

### Apple App Store: owner steps

1. **Agreements.** App Store Connect → Business → accept the **Paid Apps** agreement, and complete the
   bank and tax forms. In-app purchases don't work until this is done.
2. **Create the products.** App Store Connect → Zuno → Monetization → **In-App Purchases** → "+".
   - Choose **Non-Renewing Subscription** with the exact product ids above.
   - Set the price (India price tier), a display name and a short description.
   - Add a review screenshot of the plans screen.
   - Submit them with the app version.
3. **Turn it on for the server.** On zuno-api set `StoreBilling__AppStore__Enabled=true`.
   - Optional: `StoreBilling__AppStore__BundleId`, which defaults to `com.zuno.zuno`.
   - Leave `StoreBilling__AppStore__AllowSandbox` at `true`, because Apple's reviewers and TestFlight
     use sandbox purchases, which are never charged.
   - No Apple secret is needed: purchases are checked against Apple's public root certificate.
4. **Refund notifications.** App Store Connect → Zuno → App Information → **App Store Server
   Notifications**. Set **Version 2** and use this URL for both Production and Sandbox:
   `https://zuno-api-qon8.onrender.com/api/v1/stores/apple/notifications`
   Apple then tells Zuno about refunds and revocations, and the days are taken back.
5. **Join the 15% programme.** developer.apple.com → **App Store Small Business Program** → enrol (under
   $1M a year).
6. **Test.** Use a **Sandbox Apple Account** (Users and Access → Sandbox) on a test device or TestFlight
   build.

### What can only be tested once the store accounts exist

- A real purchase through each store's sheet, and its receipt reaching the server. Everything around
  it is tested with stand-ins: the receipt checks, using generated certificates and a fake Google
  API, and the server and app flows.
- A Google refund appearing in the voided list, and an Apple REFUND notification arriving at the URL
  above.
- Store prices showing in the app: they come from each console.
