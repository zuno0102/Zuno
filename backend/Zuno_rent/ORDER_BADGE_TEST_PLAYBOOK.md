# Rent orders badge and filters — test playbook

Hand test of the business's **Orders › Rent** screen. Two things are checked:

- The **Rent** tab badge counts only the orders waiting on the business.
- An empty filtered list always says which filter it is showing.

Run it on local servers with a phone over USB, or on live after a deploy.

## The rule

| Status | Waits on the business? | In the badge |
|---|---|---|
| Booked (new) | Yes: send it out | ✓ |
| On rent | Yes: bring it back | ✓ |
| Awaiting advance | Yes: unpaid, may need cancelling | ✓ |
| Refund due | Yes: money to give back | ✓ |
| Returned | No: done | ✗ |
| Cancelled (nothing owed) | No: done | ✗ |

The rule comes from the server's transitions table (a step the business may take), not from the app.
Messages are not in this badge; they are counted on Rent's own **Messages** tab.

**Example from the report:** 5 new, 1 on rent, 1 returned, 1 cancelled, 1 awaiting gives a badge of **7**.
With 2 on rent it would be 8.

## Before you start

| What | Value |
|---|---|
| Service API | `http://127.0.0.1:5056` (or live) |
| Rent API | `http://127.0.0.1:5057` (or live) |
| Phone | `adb reverse tcp:5056 tcp:5056` and `adb reverse tcp:5057 tcp:5057`, then `flutter run --dart-define=API_BASE_URL=http://127.0.0.1:5056 --dart-define=RENT_API_BASE_URL=http://127.0.0.1:5057` |
| Business | `demo.rent@zuno.local` / `Rent@12345` (Demo Rentals), or any business with rent items |
| Customer | `demo.renter@zuno.local` / `Rent@12345` |
| Orders | Run `node backend/Zuno_rent/tests/e2e/seed-cancellations.js` for a mix of statuses, or make them by hand (section 2) |

## 1. The badge matches the chips

| Do | Expect |
|---|---|
| Business → **Orders** → **Rent** → **Bookings**. Note the chips: Booked, On rent, Awaiting advance, Refund due | |
| Look at the **Rent** tab's badge | Booked + On rent + Awaiting advance + Refund due. Returned and Cancelled are not added |
| Look at **Status management**'s count | The same number as the badge |
| Open **Status management** | The same orders: each one has a button (Send out, Mark returned, Cancel order) or money to give back |
| Every order returned or cancelled, nothing owed | No badge on **Rent**; Status management says **Nothing to do right now** |

## 2. The badge follows each step

Start from a known count *N*.

| Do | Badge |
|---|---|
| Customer books an item with no advance (**Booked**) | N + 1 |
| Business **Send out** (Booked → On rent) | Stays N + 1 (still waits: to bring back) |
| Business **Mark returned** | N |
| Customer books an item that asks an advance and doesn't pay (**Awaiting advance**) | N + 1 |
| Customer cancels it | N |
| A paid order is cancelled (**Refund due**) | N + 1 |
| Business records the refund | N |
| Customer sends a message on an order | Unchanged; **Messages** tab count goes up |

## 3. An empty filter names itself

| Do | Expect |
|---|---|
| **Bookings** → scroll the chips → tap a status with 0, like **Cancelled 0** | **No orders in "Cancelled"**, with a button **Show all 15 orders** (the All count) |
| Tap **Show all … orders** | Every order is back; the **All** chip is chosen |
| Choose the last chip, scroll the chip row back to the start, then pull down to refresh or move an order on | The chosen chip scrolls back into sight. A selected chip is never left hidden off the edge |

## 4. Small phone

| Do | Expect |
|---|---|
| A 360dp phone (or Display size: Large) | Badge readable on the **Rent** tab; chips scroll sideways; nothing overflows |

## Automated checks (already passing)

- Rent server: `OrderCountsBusinessActsTests`. Booked, On rent, Awaiting advance and Refund due are marked; Returned and Cancelled are not.
- App: `test/features/rental/business_rentals_test.dart`, Orders › Rent group:
  - the badge counts orders to act on, not messages;
  - the report's example adds up;
  - Status management matches the badge;
  - an empty filter names itself and **Show all** works;
  - a chosen chip comes back into sight.
