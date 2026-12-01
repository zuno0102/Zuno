# Invite a worker — test playbook

Hand test of **Workers › Invite a worker**: who can be invited, and the message the business reads
for each person who can't. Every message must be a plain sentence. None may read like
`Entity "WorkerProfile" with key (...) was not found`.

Run it on local servers with a phone over USB, or on live after a deploy.

## Before you start

| What | Value |
|---|---|
| Service API | `http://127.0.0.1:5056` (or live) |
| Rent API | `http://127.0.0.1:5057` (or live) |
| Phone | `adb reverse tcp:5056 tcp:5056` and `adb reverse tcp:5057 tcp:5057`, then `flutter run --dart-define=API_BASE_URL=http://127.0.0.1:5056 --dart-define=RENT_API_BASE_URL=http://127.0.0.1:5057` |
| Accounts to make first (Sign up) | **B**: a Business partner; **W**: a Worker with an email and a mobile, for example `9876543210`; **C**: a Customer |
| Where | Sign in as **B** → **Workers** → **Invite a worker** |

Sign-in allows 5 tries a minute. If it says "Too many requests", wait a minute.

## 1. Checked on the phone, before anything is sent

| Type in Email or phone | Tap **Send invite** | Expect |
|---|---|---|
| nothing, or only spaces | ✓ | Under the field: **Enter their email or mobile number.** Nothing is sent |
| `ravi` | ✓ | **Enter an email or a 10-digit mobile number.** |
| `12345` | ✓ | Same as above |
| `ravi@` | ✓ | **Enter a valid email, like name@example.com.** |

## 2. Answered by the server

The red message shows at the top of the sheet, in the same style as the Rent item and Service forms.
The sheet stays open.

| Type | Expect |
|---|---|
| An email nobody signed up with | **No one has signed up on Zuno with … Check it, or ask them to sign up as a worker and then invite them again.** |
| A mobile nobody signed up with, like `98000 00000` | The same message, with that number |
| **B**'s own email | **That is your own account. Enter the email or mobile number of the worker you want to invite.** |
| **C**'s email or mobile | **… is signed up on Zuno, but not as a worker, so they can't be invited. Ask them to sign up as a worker.** It must not say "Customer" |

Start typing again after any of these: the red message goes away.

## 3. Found however it is typed

Each of these invites **W**. Between tries, remove **W** from the workers list, or ask **W** to turn down the invite.

| Type | Expect |
|---|---|
| **W**'s email in a different case, like `Ravi.Kumar@Example.COM` | Sheet closes; at the bottom: **Invite sent to … They join your workers list when they accept.** |
| `9876543210` | Same |
| `+91 98765 43210` | Same |
| `09876543210` | Same |

## 4. Already linked

| Situation | Type **W** again | Expect |
|---|---|---|
| Invited, **W** has not answered | ✓ | **You have already invited Ravi Kumar. They haven't answered yet.** |
| **W** accepted | ✓ | **Ravi Kumar is already in your workers list.** |
| **W** turned it down | ✓ | Invite sent again; **W** sees a new invite |
| **B** removed **W** | ✓ | Invite sent again |

## 5. Inviting to a job uses the same lookup

| Do | Expect |
|---|---|
| **Invite them to** → an open job or **A new date…**, then type an unknown email | The section 2 message, plus **Or record them under "Hired offline" instead.** |
| Same, with **W**'s mobile `+91 98765 43210` | **Job offer sent to …** |

## Automated checks (already passing)

- Service: `InviteWorkerCommandHandlerTests`, 28 cases: every row above, plus "no message names an internal entity".
- App: `test/invite_worker_dialog_test.dart`, 7 cases: the phone-side checks, the server message in the sheet, the message clearing on typing, and the confirmation after sending.
