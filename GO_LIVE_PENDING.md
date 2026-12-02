# Going live: what is still pending

The list of what stands between Zuno and real users, as of version 1.26.0 (2 December 2026).
Items are ticked here when done, in the same change that does them.

Who does it:
- **Owner:** needs the owner's account, money, documents or decision.
- **Dev:** code work.
- **Both:** the owner gives something, then dev builds.

## 1. Switch on what 1.26.0 built (settings only, no code)

Each of these is in the code and stays off until its settings are added on Render. Turning it on
needs no new release.

| # | What | Settings | Who |
|---|---|---|---|
| 1.1 | **Mobile OTP by Firebase** | **Firebase:**<br>• Blaze billing<br>• SMS region policy: India only<br>• one real sign-up test<br>**Render** (zuno-api and zuno-rent-api):<br>• `PhoneOtp__Mode=Firebase`<br>• `PhoneOtp__FirebaseProjectId=zuno-85845`<br>• delete `PhoneOtp__Fast2SmsApiKey`<br>Until then, a host still set to the removed `Fast2Sms` runs as before (no code at sign-up; the Rent code is shown in the app) | Owner |
| 1.2 | **Photos in a bucket** (Render's disk loses uploads on every deploy) | Cloudflare R2 (or S3): one public bucket and one private bucket. Set `FileStorage__Provider=S3` and the `FileStorage__S3__*` values on all three services (see DEPLOYMENT.md), then copy existing files with `backend/tools/copy-uploads-to-bucket.ps1` | Owner |
| 1.3 | **Emails**: password reset, welcome, worker invite, booking | An SMTP provider (Brevo has a free tier). On zuno-api set:<br>• `Email__Provider=Smtp`<br>• `Email__Host`<br>• `Email__Username`<br>• `Email__Password`<br>• `Email__FromAddress`<br>Until then, forgot password sends nothing | Owner |
| 1.4 | **Rent and Marketplace notices in the bell** | `InternalApi__Key`: the same value on all three services | Owner (check) |
| 1.5 | Delete the unused Fast2SMS API key in the Fast2SMS account (it was shared in chat) | — | Owner |

## 2. Money (real payments)

| # | What | Who |
|---|---|---|
| 2.1 | Razorpay **live** account: KYC, bank, live keys on Render (test keys `rzp_test_…` are live today) | Owner |
| 2.2 | Worker wage payouts: RazorpayX (usually needs a current account) | Owner |
| 2.3 | Marketplace settlement to businesses: Razorpay Route or an equivalent marketplace setup | Both |
| 2.4 | One small real payment of each kind, with a refund: plan, hiring post, rent advance, Marketplace order, wage payout | Both |
| 2.5 | Payment interrupted (app closed after paying): check it still settles, using Razorpay webhooks | Both |
| 2.6 | **Real UPI check for worker payouts.** Today any well-formed UPI ID passes (`PayoutDestinationCheck` placeholder) | Dev |

## 3. Hosting and data safety

| # | What | Who |
|---|---|---|
| 3.1 | Paid Render plan for all three services. The free plan sleeps, so the first request takes about 22 seconds | Owner |
| 3.2 | Paid Neon plan (free compute suspends after 5 minutes idle) and **backups / point-in-time restore**, with one restore tested | Owner |
| 3.3 | Error tracking: Sentry for the servers, and Sentry or Crashlytics for the app | Both |
| 3.4 | Security pass:<br>• rotate the JWT signing key, the database password and anything shared<br>• check CORS<br>• check rate limits<br>• review Super Admin accounts | Both |
| 3.5 | Remove test data from live. Review with `backend/tools/live-test-data-report.sql`, which is read-only | Owner decides |

## 4. Legal and support

| # | What | Who |
|---|---|---|
| 4.1 | Company name, contact email and postal address in `mobile/assets/legal/legal.json` (empty today) | Owner |
| 4.2 | **Grievance Officer** name and contact (IT Rules 2021 and the DPDP Act), also empty | Owner |
| 4.3 | Confirm the terms' "no refund for a partly used plan" wording | Owner |
| 4.4 | GST registration and invoices for plan and fee sales (ask an accountant) | Owner |
| 4.5 | A support contact (email or WhatsApp) shown in Help | Owner |

## 5. Publishing

| # | What | Who |
|---|---|---|
| 5.1 | Google Play Console account | Owner |
| 5.2 | AAB build, Play App Signing, store listing, Data safety form, content rating | Both |
| 5.3 | Add Play's app-signing SHA-1 and SHA-256 to Firebase, or OTP fails on Play installs | Owner |
| 5.4 | iPhone:<br>• Apple Developer account<br>• a Mac to build<br>• APNs key in Firebase<br>• `FIREBASE_IOS_URL_SCHEME` build setting<br>• App Store review | Both |
| 5.5 | Custom domain. Then update Firebase authorized domains, the reset-password link (`Email__ResetPasswordUrl`) and the privacy URLs | Both |

## 5a. Play Store and App Store

The builds meet the stores' technical rules, and the answers for every console form are written in
[STORE_SUBMISSION.md](STORE_SUBMISSION.md). The owner's console steps:

| # | What | Who |
|---|---|---|
| 5a.1 | Firebase test phone numbers (+91 99999 00001/2, code 123456) and three demo accounts (customer, business, worker) for the reviewers | Owner |
| 5a.2 | Play Console: build the AAB with `mobile/tools/build-play-bundle.ps1`, upload it, and fill in Data safety, content rating, target audience 18+, ads (No), financial features and app access from STORE_SUBMISSION.md | Owner |
| 5a.3 | A closed test with 12 testers for 14 days (new personal developer accounts) | Owner |
| 5a.4 | After Play App Signing, add Play's signing SHA-1 and SHA-256 to Firebase | Owner |
| 5a.5 | App Store:<br>• Mac and Xcode<br>• `pod install`<br>• signing<br>• the `FIREBASE_IOS_URL_SCHEME` setting<br>• an APNs key in Firebase<br>• App Privacy and age rating from STORE_SUBMISSION.md | Owner |
| 5a.6 | Store graphics: feature graphic 1024×500 and phone screenshots (iPhone 6.9" and 6.5") | Owner |
| 5a.7 | Settle in-app payments for digital items (plans, hiring-post fees) and reporting and blocking of user content. Both stores require these before review | Both |

## 6. Development still to do

| # | What | Notes |
|---|---|---|
| 6.1 | **Push notifications** (Firebase Cloud Messaging) | Notices show only while the app is open today |
| 6.2 | **Business verification rules** | `BusinessVerificationCheck` is a placeholder, so every business passes. Needs the owner's rules |
| 6.3 | **Worker ratings** (two-sided reviews) | Workers have no rating source yet |
| 6.4 | **Forgot password by SMS OTP** | Email reset exists (1.3); SMS reset would need no email |
| 6.5 | **B2B buyer plan** | Can't be bought yet. The app no longer promises it |
| 6.6 | **Phase 2 pricing**: verified badge, featured listing, banner promotion, ad plans | Demo first |
| 6.7 | Firebase **App Check**, so others can't spend the SMS budget | |
| 6.8 | Account deletion: Rent and Marketplace can't tell an owner is gone, and rely on the pause call. Open Rent and Marketplace orders aren't checked before deletion | Gap noted in 1.26.0 |

## 7. Before launch day

- A full day as each role on a real phone: customer, business, worker and Super Admin.
- Server asleep: the first request after a quiet hour.
- Two people booking the last rent item at once, on live.
- A plan ending: listings pause, and renewal brings them back.
- A load test on the paid hosting.
- A rollback: redeploy the previous release and restore the database, once.
