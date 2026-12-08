# Marketplace Quick post: demo and test playbook

A hand demo and test of **Marketplace › Quick post**: a shop product on one short form — category,
photos, product name, price and stock — with colours and sizes only when they are added. Every
message must be a plain sentence.

Run it on local servers with a phone over USB, or on live after a deploy.

## Before you start

| What | Value |
|---|---|
| Servers | Service and Marketplace (local or live) |
| Accounts | **B1**: a Business partner on the free **Basic** plan with **no** live listing, and a business address set. **B2**: a Business partner on Basic that already has 1 live listing. **B3**: a Business partner with no business address. **C**: a Customer |
| Where | Sign in as **B1**, then **Catalog → Marketplace** |
| Photos | 2 or 3 product photos on the phone |

## 1. The buttons

| Do | Expect |
|---|---|
| Open Marketplace as **B1** | **Quick post** beside **+ Add post**. Add post still opens the long form, unchanged |
| A narrow phone (360 dp) | The two buttons stack, Add post above Quick post; neither runs off the screen |
| Open a filtered tile list (e.g. Stock) | Neither button shows |
| As **B2**, tap Quick post | Lock, then the **Plans** screen. No form opens |

## 2. The form

Fields, top to bottom: **Category \***, the category's required details (only when it has any,
each marked \*), **Photos \***, **Product name \***, **Price \***, **Stock \***, **Colours and sizes
(optional)**, **More details** (optional Detail / Value rows), **Post now**. Every field marked \*
must be filled in.

| Do | Expect |
|---|---|
| Open the Category dropdown | Product sub-categories only (Sarees, Shirts, Mobiles…). No B2B lots, food offers or adverts |
| Pick **Sarees** | Product name fills in as **Sarees** |
| Type **Red silk saree**, then pick **Shirts** | The typed name stays |
| Pick a sub-category with required details (e.g. Vehicles) | Its required details (KM driven, Fuel, Model year) show under Category; optional ones do not |
| Stock | Starts at **1**; − stops at 1; + adds one |
| **More details** › **Add a detail**, type Fabric / Silk, post | The product shows Fabric: Silk; a row left empty is not sent |
| Fill only Detail, leave Value empty, Post now | **Fill it in.** under Value; nothing is sent |

## 3. Checks before anything is sent

| Do | Expect |
|---|---|
| Tap **Post now** on an empty form | **Choose a category.** and **Enter a valid price.** Nothing is sent |
| Clear the name, tap Post now | **Product name is required.** |
| Everything filled, no photo | **Add at least one photo of the product.** at the top |
| A required detail empty | Its message under the field; nothing is sent |

## 4. Colours and sizes

| Do | Expect |
|---|---|
| Tap **Add colour / size**, add Green with stock 4 | Green shows in the list; **Colour** and **Size** boxes appear for the product itself |
| Tap Post now with both boxes empty | **Give this one a colour or size too.** |
| Type **Red**, Post now | Posted with two variants: Red (the price and stock above) and Green |

## 5. Posting

| Do | Expect |
|---|---|
| Fill everything, one photo, Post now | The form closes; **Posted "Red silk saree".** with **Add details** |
| Look at the list | The new post at the top: cover photo, price, Live |
| Tap **Add details** | The full form opens editing this post: name, price, stock, condition New |
| Sign in as **C** and open the Marketplace home | The post shows with its photo and price |
| Open it as **C** | Condition New, ships to all of India, the stock given |
| As **B1**, tap Quick post again | Lock, then Plans (the 1 free listing is used) |

## 6. Leaving and errors

| Situation | Expect |
|---|---|
| Close with a photo, price or typed name | **Post not saved yet**: Save post / Discard. Discard closes with nothing sent |
| Close with nothing entered (or only a category) | Closes with no question |
| **B3** (no address) taps Post now | **Add your business address in your profile. Your posts are shown where your business is.** The form stays open and nothing is lost |
| Airplane mode, then Post now | The error at the top; the form keeps what was entered; Post now again sends it |
| A photo fails to upload (e.g. over 10 MB) | The post is saved; the message says which photo to add again in **Add details** |

## 7. Nothing else changed

| Check | Expect |
|---|---|
| **+ Add post** | The long form works as before |
| Category squares | Open the long form in that category, as before |
| Editing an older post | Unchanged |
