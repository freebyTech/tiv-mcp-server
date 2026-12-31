# tiv-mcp-server

An open source [Model Context Protocol](https://modelcontextprotocol.io) server that lets AI assistants work with a user's [trackItsValue](https://www.trackitsvalue.com) data, with that user's permission.

It is a thin wrapper: it handles sign-in, defines tools, and passes each call through to the trackItsValue API using the user's own token. It holds no business logic and has no database access. Levels and permissions stay enforced by the API.

> **Status:** in production. The hosted server is at `https://mcp.trackitsvalue.com/mcp` (Streamable HTTP). It offers 90 tools, all listed under [Tools](#tools), and the trackItsValue API accepts its tokens.

With the user's sign-in and consent, an assistant can:

- **Read** budgets, accounts, holdings, recurring items, trends, the debt payoff plan, wealth over time and notifications.
- **Create a budget:** ask the user the New Budget Wizard's questions and build their first budget from the answers, or copy an earlier month.
- **Change a budget:** record, split, combine and move transactions; add, change and remove items and categories; close, reopen and delete a month's budget.
- **Change accounts:** create and rename accounts and their categories, add and correct transactions, transfer between accounts, mark transactions verified, set a balance, and close or reopen a month.
- **Change holdings:** add, correct and remove purchase lots and watched assets.

To connect an assistant, add that address as a custom connector (in Claude: Settings > Connectors > Add custom connector) and leave the client ID empty. The assistant registers itself, the user signs in with their trackItsValue login and consents, and the tools appear.

Every tool has a title, and says whether it only reads, adds, or replaces or removes data, so an assistant can ask the user before a change.

Technologies currently used are:

- .NET 10.0
- The official MCP C# SDK (`ModelContextProtocol.AspNetCore`)

## Installing Required Tools

| Tool                             | URL                                            |
| -------------------------------- | ---------------------------------------------- |
| Git                              | https://git-scm.com/downloads                  |
| Install Latest .NET 10.0 SDK     | https://www.microsoft.com/net/download/windows |
| Node 22+ (for the MCP Inspector) | https://nodejs.org/en/                         |

## Configuration

All configuration comes from environment variables. Every setting in the table is required; the server refuses to start if one is missing, and nothing defaults to a real environment. See `.env.example`. The optional settings are described under [Monthly tool call allowance](#monthly-tool-call-allowance) and [Seeing where a tool call's time goes](#seeing-where-a-tool-calls-time-goes).

| Variable                | Purpose                                                           |
| ----------------------- | ----------------------------------------------------------------- |
| `MCPAPP__TIVAPIBASEURL` | Base URL of the trackItsValue API that tool calls are passed to   |
| `MCPAPP__TIVAGENTAPIBASEURL` | Base URL of the trackItsValue agent API, which writes the compact summaries |
| `MCPAPP__STSAUTHORITY`  | OAuth authorization server (Auth0 tenant URL) that issues the tokens this server accepts |
| `MCPAPP__STSAUDIENCE`   | This server's own public URL including `/mcp`. Tokens must be issued for it, and it is published as the OAuth resource |
| `MCPAPP__STSADDITIONALAUDIENCES` | Optional. Further audiences whose tokens are accepted, separated by commas. Empty by default: only tokens issued for this server are accepted. See "Calls from a first-party service" |
| `MCPAPP__TIVFINAPIBASEURL` | Optional. Base URL of the trackItsValue financial news API. Only when it is set are the news source tools offered. See "Managing news sources" |
| `MCPAPP__METERTOOLCALLS` | Optional, default `true`. `false` stops tool calls counting against the user's monthly assistant allowance. Set only on the internal copy, which the in-app advisor calls: its questions are counted against the advisor's own allowance. |

## Sign-in and authorization

The server is an OAuth 2.0 protected resource, following the MCP authorization specification.

1. An assistant calls `/mcp` without a token and receives `401` with a `WWW-Authenticate` header pointing at the protected resource metadata.
2. The metadata (`/.well-known/oauth-protected-resource/mcp`) names this server as the resource, the authorization server to use, and the scopes it supports.
3. The assistant sends the user to the authorization server to sign in with their existing trackItsValue login and consent.
4. The assistant calls `/mcp` with the access token. The server validates the issuer, the signature (keys discovered from the authority), the lifetime, and that the audience is this server.
5. Tools pass the same token on to the trackItsValue API, which is configured to trust this server's audience, resolves the user, and enforces levels and privileges itself.
6. When the access token expires, the server answers `401` again. An assistant that asked for `offline_access` holds a refresh token. It gets a new access token from the authorization server and carries on, and the user does not sign in again.

Tokens issued for any other audience are rejected. Refresh tokens pass between the assistant and the authorization server only: this server never receives, logs or stores one.

| Scope            | Meaning                                                                                       |
| ---------------- | --------------------------------------------------------------------------------------------- |
| `data:read`      | The assistant may read the user's data                                                        |
| `data:write`     | The assistant may change the user's data                                                      |
| `offline_access` | The assistant may get a refresh token and stay signed in after its access token expires. It gives no access to data |

The data scopes are the user's consent for the assistant. The trackItsValue API is where they are enforced.

`offline_access` is published even though the MCP specification (2026-07-28) says a server should leave it to the client to add. Assistants that follow the earlier rules ask only for the scopes the server publishes, and Auth0 issues a refresh token only when `offline_access` is asked for.

### Auth0 setup

These steps are done by hand in the Auth0 dashboard; nothing in this repository changes a tenant.

1. **Create an API** for the MCP server. Set its identifier to the server's public URL including `/mcp` (the value of `MCPAPP__STSAUDIENCE`). The identifier cannot be changed later. Use RS256 signing. Each environment (production, beta, local development) needs its own API, because each has its own URL.
2. **Add the permissions** `data:read` and `data:write` to that API.
3. **Enable the Resource Parameter Compatibility Profile** for the tenant (Settings > Advanced), so Auth0 honors the `resource` parameter MCP clients send and issues tokens for the MCP API.
4. **Register a client application** for each assistant or tool that will connect, with no client secret (Single Page or Native type), and add the client's redirect URL to its Allowed Callback URLs. Auth0 compares the URL exactly: `localhost` and `127.0.0.1` are different.
5. **Authorize the application for the API.** On the API's Application Access tab, under User Delegated Access, authorize the application and tick both permissions. Without this Auth0 refuses the sign-in with `Client "..." is not authorized to access resource server "..."`.
6. **Check the access token lifetime** in the API's settings. The default is 24 hours.
7. **Allow refresh tokens**, so assistants stay signed in after the access token expires. Turn on Allow Offline Access on the API, and on each application turn on the refresh token grant, rotation and lifetimes. The exact steps and recommended values are in [docs/AUTH0-REFRESH-TOKENS.md](docs/AUTH0-REFRESH-TOKENS.md).

Steps 4 and 5 register one assistant by hand. To let any assistant connect without that, turn on Client ID Metadata Documents (CIMD), where the assistant's client ID is a web address Auth0 reads to learn who it is:

1. **Settings > Advanced:** turn on **Client ID Metadata Document Registration**, then **CIMD with Dynamic Registration** beneath it. Sign-in through such a client fails while the tenant has active Rules; use Actions.
2. **Promote each sign-in connection to domain level** (Authentication > the connection > Settings > Promote Connection to Domain Level). These clients are third-party applications and can use only domain-level connections.
3. **Grant them the API by default.** On the MCP API's Settings tab, under Default Permissions for Third Party Apps, set User-Delegated Access to Authorized with `data:read` and `data:write`.

Auth0 then lists `client_id_metadata_document_supported` in its metadata (`/.well-known/oauth-authorization-server`). The switches are tenant-wide; step 3 is per API. Dynamic Client Registration is the older alternative; [docs/AUTH0-REFRESH-TOKENS.md](docs/AUTH0-REFRESH-TOKENS.md) section 7 covers both.

The trackItsValue API also has to trust the MCP API's identifier as a valid audience. That is configuration of the API, not of Auth0.

## Building this project

```
# Building the server
cd ./src
dotnet build tivMcp.Api.sln

# Running unit tests
dotnet test tivMcp.Api.sln

# Checking code formatting
cd ..
dotnet tool restore
dotnet csharpier --check src

# Build via the docker build file (also runs the unit tests)
docker build ./src -t tiv-mcp-budget
```

## Running locally

Set the variables from `.env.example` in your shell, then:

```
cd ./src/tivMcp.Api
dotnet run
```

The MCP endpoint is `http://localhost:5200/mcp` (Streamable HTTP) and the health probe is `http://localhost:5200/health`.

To explore it with the MCP Inspector:

```
npx @modelcontextprotocol/inspector
```

The current Inspector needs Node 22.23.4 or newer. Open it from the link printed in its terminal, which carries its session token.

Choose the **Streamable HTTP** transport and enter `http://localhost:5200/mcp`. The Inspector will be challenged to sign in, so:

- `MCPAPP__STSAUDIENCE` must be `http://localhost:5200/mcp`, with an API of that identifier at the authorization server.
- In the Inspector's authentication settings, enter the client ID of an application registered as described under "Auth0 setup", and the scope `data:read data:write offline_access` (`offline_access` gets it a refresh token).
- The Inspector shows the redirect URL it uses (`http://127.0.0.1:6274/oauth/callback` by default). That exact URL must be in the application's Allowed Callback URLs.

After signing in, run the `get_server_info` tool to confirm the connection.

## Tools

Every tool runs as the signed-in user. This server is a pass-through to two services that
each keep their own job: the trackItsValue API owns the data and decides what a user may do,
and the trackItsValue agent API owns the conversion between the API's JSON and the compact form
an assistant works with. No budget rules live here.

### Calls from a first-party service

An assistant signs the user in for this server's own audience (`MCPAPP__STSAUDIENCE`), and by default a token issued
for anything else is refused. A service of your own that already holds the token a user got by signing in to the
website (issued for the trackItsValue API's audience) can be allowed to call the tools with it: name that audience in
`MCPAPP__STSADDITIONALAUDIENCES`. Only name audiences the trackItsValue API itself accepts. This server does nothing
with a token except pass it to that API, so such a token opens nothing here that it does not already open there; the
API still decides what the user may do. The protected resource metadata keeps naming only this server's audience.

Keep that setting away from the copy the internet reaches. The Helm chart can run a second copy for it
(`internal.enabled`): the same image and settings, a Service named `<fullname>-internal` with no Ingress, and the
only copy given `MCPAPP__STSADDITIONALAUDIENCES`. The first-party service calls
`http://<fullname>-internal.<namespace>.svc:8080/mcp` inside the cluster; the copy behind the Ingress accepts only
tokens issued for this server.

### Reading

Most read tools call a single trackItsValue API endpoint and return its JSON unchanged. The two
summary tools get the same JSON, hand it unchanged to the agent API, and return the short text
summary it writes.

| Tool                       | API endpoint                                      | Description                                                                 |
| -------------------------- | ------------------------------------------------- | --------------------------------------------------------------------------- |
| `get_server_info`          | (none)                                            | Name and version of the running MCP server                                  |
| `list_budgets`             | `GET budgeting/budgets/list/{count}`              | The user's most recent monthly budgets, newest first                        |
| `get_budget`               | `GET budgeting/budgets/{name}/{year}/{month}`     | One month's budget: totals, categories, items and actuals                   |
| `get_budget_summary`       | the same, then agent `POST budget-agent/summarize-budget` | One month's budget as a short text summary; far smaller than `get_budget`. Optional `category` and `item` narrow it to one part |
| `list_accounts`            | `GET accounting/accounts/all`                     | The user's accounts                                                         |
| `get_accounts_overview`    | `GET accounting/accounts/all/{year}/{month}`      | All accounts for one month, with balances and that month's transactions     |
| `get_accounts_summary`     | the same, then agent `POST budget-agent/summarize-accounts` | All accounts for one month as a short text summary; far smaller than `get_accounts_overview` |
| `get_user_status`          | `GET user/status`                                 | The user's level, experience points and counts of budgets and accounts      |
| `list_finances`            | `GET finances/memberships`, `GET finances/assistant` | The Finances the user can work in (their own and those shared with them, with role and status) and where this assistant works now |
| `use_finances`             | `PUT finances/assistant`                          | Point this assistant at a Finances the user has joined, or back at their own. Remembered until changed; every other tool then works there |
| `list_trend_items`         | `GET budgeting/lineage/groups`                    | The budget items that can be followed across months, each with its id. Needs level 4 |
| `get_item_trends`          | `GET budgeting/lineage/trends?continuanceIds=`    | Budgeted and actual amounts per month for the given items. Needs level 4    |
| `get_total_wealth_outlook` | `GET dashboards/total-wealth?range=`              | Wealth over time, one point per closed month                                |
| `get_holdings_overview`    | `GET tracking/holdings/summary` (with `?date=` for `asOfDate`), then `POST budget-agent/summarize-holdings` on the agent API | Text summary of everything the user holds: totals, then each account with one line per asset (quantity, price, value, cost, gain or loss). Needs the asset tracking level |
| `get_holdings_for_month`   | `GET tracking/holdings/summary/{year}/{month}`, then `POST budget-agent/summarize-holdings` | The same, valued for one month, with each account's change in value that month |
| `get_account_holdings`     | `GET tracking/holdings/account/{accountId}`       | One account's holdings, one entry per purchase lot; optional `year` and `month` |
| `list_watched_holdings`    | `GET tracking/holdings/watched`                   | Assets the user watches but does not own                                    |
| `list_holding_sales`       | `GET tracking/holdings/sales?accountId=`          | Sales recorded in one account, newest first; optional `assetDefinitionId`   |
| `get_holding_sale_lines`   | `GET tracking/holdings/sales/{saleId}/lines`      | The purchase lots behind one sale                                           |
| `list_holdings_tax_years`  | `GET tracking/holdings/tax-years`                 | The tax years the user has taxable events in                                |
| `get_holdings_tax_summary` | `GET tracking/holdings/tax-summary/{year}`        | Ordinary income, short-term and long-term gains and losses for one year     |
| `get_account_holdings_journal` | `GET tracking/holdings/account/{accountId}/journal` | Non-financial events recorded for one account's holdings              |
| `get_holding`              | `GET tracking/holdings/{holdingId}`               | One holding (one purchase lot) with its transactions                        |
| `get_holding_journal`      | `GET tracking/holdings/{holdingId}/journal`       | Non-financial events recorded for one holding                               |
| `list_open_lots`           | `GET tracking/holdings/sales/lots?accountId=&assetDefinitionId=` | The lots of one asset still held in an account, with the gain or loss a sale would realise and short or long term; optional `price` and `asOf` |
| `search_assets`            | `GET tracking/assets/search?q=`                   | Find an asset by ticker or name; gives the `assetDefinitionId` other tools take |
| `list_asset_classes`       | `GET tracking/assets/classes`                     | The classes of asset that are tracked                                       |
| `get_asset_price_history`  | `GET tracking/assets/definitions/{id}/prices?fromDate=` | Daily prices of one asset between two days; `fromDate` is required, since the API otherwise returns every price it has |
| `list_recurrences`         | `GET accounting/recurrences`                      | Everything set to repeat: paychecks, bills, payments, interest and fees     |
| `get_account_recurrences`  | `GET accounting/accounts/{accountId}/recurrences` | What repeats in one account                                                 |
| `get_recurrence`           | `GET accounting/recurrences/{recurrenceId}`       | One repeating entry in full                                                 |
| `get_recurrence_expected_amount` | `GET accounting/recurrences/{id}/expected/{year}/{month}` | What a repeating entry is expected to be in a given month            |
| `get_debt_payoff_plan`     | `GET budgeting/debt-snowball/plans/active`        | The debt payoff plan the user adopted, with progress; says so when there is none |
| `get_account_monthly_deposits` | `GET accounting/accounts/{accountId}/monthly-deposits` | The total paid into an account in each of the months before a given month |
| `get_account_activity_months` | `GET accounting/accounts/{accountId}/actual-months` | The months an account has transactions in                              |
| `get_category_trends`      | `GET budgeting/lineage/category-trends?categoryTemplateId=` | Budgeted and actual per month for a whole category. Needs level 4 |
| `list_trend_groupings`     | `GET budgeting/lineage/groupings`                 | The user's saved selections of items to follow together. Needs level 4      |
| `list_notifications`       | `GET notifications`                               | The user's notifications, newest first; by default only those not dismissed |

### Changing holdings

Each of these is one request to the trackItsValue API, which saves it or refuses it; nothing is worked out here.
The API tells the user's open pages that their holdings changed, so the website marks the lot.

| Tool             | API endpoint                              | Description                                                                 |
| ---------------- | ----------------------------------------- | --------------------------------------------------------------------------- |
| `lookup_asset`   | `POST tracking/assets/definitions/lookup` | Make an asset known by its ticker symbol and get its `assetDefinitionId`. Returns the one already known when there is one |
| `add_holding`    | `POST tracking/holdings`                  | Add one purchase lot to an account, or a watched asset when no account is given. `recordWithdrawal` also records the cost as a withdrawal from the account's cash |
| `update_holding` | `PUT tracking/holdings/{holdingId}`       | Correct a lot. Every field is replaced, so read it with `get_holding` first  |
| `remove_holding` | `DELETE tracking/holdings/{holdingId}`    | Remove a lot recorded by mistake. Refused when the lot has recorded sales    |

### Selling, swapping and transferring holdings

These record a disposal, which has tax consequences: the API works out the cost basis, the gain or loss and its
term from the lots named, and writes the tax events. Nothing of that is worked out here. Each tool tells the
assistant to show the user what will be recorded and get their yes first, and every one can be undone.

| Tool                            | API endpoint                                    | Description |
| ------------------------------- | ----------------------------------------------- | ----------- |
| `list_holding_sale_categories`  | `GET tracking/holdings/sales/categories`        | The account categories the cash from a sale can go into |
| `list_holding_transfer_targets` | `GET tracking/holdings/transfers/targets`       | The accounts a holding can be transferred into, with their categories |
| `preview_holding_sale`          | `POST tracking/holdings/sales/preview`          | What a sale would record, per lot and in total, without recording it |
| `sell_holding`                  | `POST tracking/holdings/sales/execute`          | Sell lots for cash: `lots` says how much comes from each lot; the total quantity sent is their sum |
| `swap_holdings`                 | `POST tracking/holdings/swaps/execute`          | Swap one asset for another in the same account, as one record |
| `transfer_holding`              | `POST tracking/holdings/transfers/execute`      | Change a lot's owner, account or label. `treatment` is `labelChange`, `contribution` or `taxableOwnershipChange`, sent as the API's number |
| `reverse_holding_sale`          | `DELETE tracking/holdings/sales/{saleId}`, `POST tracking/holdings/journal/{eventGroupId}/reverse` | Undo a sale, swap or transfer |

### Stock splits

trackItsValue applies a split (or reverse split) to a user's lots by itself when the split happened after
the lot was entered. A split from before a lot was entered may or may not be in the share count the user
typed, so the user is asked; these tools read the questions and record the answers. An answer can be
changed later, which also undoes a split that was applied automatically.

| Tool                             | API endpoint                                 | Description |
| -------------------------------- | -------------------------------------------- | ----------- |
| `list_holding_split_questions`   | `GET tracking/holdings/splits/questions`     | The past splits the user has to be asked about, one per lot and split, with the share count each lot would have |
| `list_holding_split_decisions`   | `GET tracking/holdings/splits/decisions`     | What was decided so far: applied (before and after) or already included; optional `holdingId` |
| `answer_holding_split_questions` | `POST tracking/holdings/splits/answers`      | Apply a split to a lot, or record that the entered count already includes it. All answers are saved or none |

### Changing a budget

Each of these mirrors a tool of the agent API, with the same name and arguments, plus the year,
month and budget name that say which budget to work on. The server gets the budget, the month's
accounts and the budget templates from the API, has the agent API apply the tool
(`POST budget-agent/apply-tool`), and saves the edited budget with `PUT budgeting/budgets`, the
same call the website makes on Save. If the tool cannot do what was asked, or either service
refuses, nothing is saved. These tools need a connection that was granted `data:write`.

| Tool                     | Description                                                                |
| ------------------------ | -------------------------------------------------------------------------- |
| `create_budget`          | Create a month's budget as a copy of an earlier month, without its transactions (`POST budgeting/budgets/copy`) |
| `get_budget_wizard_questions` | List the New Budget Wizard's questions, worded and ordered as on the website, with the answer each one fills. A fixed list: calls no service, reads nothing of the user's, and is not counted (read-only) |
| `create_budget_from_answers` | Create a month's budget from the user's answers to those questions, as the website's wizard does; this is how a first budget is made (`POST budgeting/budgets/createNewBudget`) |
| `add_actual`             | Record a transaction against a budget item                                 |
| `add_actuals`            | Record up to 50 transactions in one month at once, all or nothing, saved once; optionally as one combined transaction |
| `split_actual`           | Split a transaction between budget items; the parts stay one combined transaction |
| `combine_actuals`        | Mark transactions as one combined transaction (one bank line), or add to an existing combination |
| `separate_actuals`       | Take transactions out of their combined transaction                        |
| `update_actual`          | Change a transaction's amount, description or date                         |
| `move_actual`            | Move a transaction to another budget item                                  |
| `set_actual_account`     | Change which account a card purchase, cash withdrawal or transfer is linked to, or remove the link |
| `set_item_account`       | Set or remove a budget item's default account                              |
| `reorder_category`       | Move a category to another place in the budget                             |
| `reorder_item`           | Move an item to another place within its category                          |
| `set_budget_prediction`  | Snapshot what each category is budgeted, to measure the month against (`POST budgeting/budgets/{id}/set-prediction`) |
| `close_budget`           | Close a month's budget (`POST budgeting/budgets/{id}/close`)             |
| `reopen_budget`          | Reopen a closed budget (`POST budgeting/budgets/{id}/reopen`)            |
| `delete_budget`          | Delete a month's whole budget (`DELETE budgeting/budgets`)                |
| `delete_actual`          | Delete a transaction                                                       |
| `add_item`               | Add a budget item to a category                                            |
| `update_item`            | Change an item's budgeted amount or name                                   |
| `delete_item`            | Delete an item and its transactions                                        |
| `add_category`           | Add a category                                                             |
| `update_category`        | Rename a category                                                          |
| `delete_category`        | Delete a category, its items and their transactions                        |
| `move_budget`            | Move budgeted amount from one item to another                              |
| `update_estimates`       | Set the month's estimated income and spending                              |
| `rectify_item`           | Set an item's budgeted amount to what was spent                            |
| `rectify_category`       | The same for every item in a category                                      |
| `rectify_budget`         | The same for every item in the budget                                      |
| `get_available_accounts` | List the accounts and account categories a transaction can be linked to (changes nothing) |

### Changing accounts

This tool makes one call to the trackItsValue API and returns its JSON unchanged. It needs a
connection that was granted `data:write`.

| Tool                          | API endpoint                                    | Description                                                                 |
| ----------------------------- | ----------------------------------------------- | --------------------------------------------------------------------------- |
| `verify_account_transactions` | `POST accounting/accounts/verify-transactions`  | Mark one account's transactions in one month as verified (or not), for the whole month or the 1st through a given day. Has a dry run, and is safe to repeat |

The rest of the account tools do what the website's account page does. Most mirror a tool of the
agent API: the server gets the month's accounts, the account templates and the account types from
the API, has the agent API apply the tool (`POST budget-agent/apply-account-tools`), and saves the
edited accounts with `PUT accounting/accounts`, the call the website makes on Save. If the tool
cannot do what was asked, or either service refuses, nothing is saved. Accounts, categories and
transactions are given by name.

| Tool                               | Description                                                              |
| ---------------------------------- | ------------------------------------------------------------------------ |
| `list_account_options`             | List the account types, their sub types, and each sub type's category and transaction types (read-only) |
| `create_account`                   | Create an account (`POST accounting/accounts/createAccount`)            |
| `rename_account`                   | Rename an account                                                        |
| `remove_account`                   | Hide an account that has history, or delete one that never had a transaction |
| `add_account_category`             | Add a category (a fund) to an account                                    |
| `rename_account_category`          | Rename a category                                                        |
| `add_account_transaction`          | Add a deposit or withdrawal directly to an account                       |
| `update_account_transaction`       | Change a transaction, or move it to another category of the account     |
| `delete_account_transaction`       | Delete a transaction that was entered directly in an account            |
| `set_account_transaction_verified` | Mark one transaction verified, or clear the mark                         |
| `combine_account_transactions`     | Mark transactions of one account as one combined transaction, or extend a combination |
| `separate_account_transactions`    | Take transactions out of their combined transaction                      |
| `transfer_between_accounts`        | Move money directly between two accounts, outside the budget             |
| `set_account_balance`              | Preview or set an account's balance on given dates (`POST accounting/accounts/{id}/set-balance-as-of`) |
| `set_up_account_interest`          | Set up the recurring interest on an account from its yearly rate (`POST accounting/accounts/{id}/recurrences/interest`) |
| `get_months_status`                | Which months' budgets and accounts are closed, can be closed, or are blocked (`GET accounting/accounts/months-status`, read-only) |
| `close_account_month`              | Close a month for all accounts (`POST accounting/accounts/close-month/{year}/{month}`) |
| `reopen_account_month`             | Reopen a closed month (`POST accounting/accounts/reopen-month/{year}/{month}`) |

Not covered: recurring account transactions other than interest, editing an existing Set Value entry and image
attachments. Holdings have their own tools, under [Changing holdings](#changing-holdings).

### Changing recurring items

A recurring item is a rule that posts a bill, income, payment or interest by itself. These change a rule that is
already there; a new one (other than account interest, `set_up_account_interest`) is set up on the website, where
the item it belongs to is chosen.

| Tool                 | API endpoint                                            | Description |
| -------------------- | ------------------------------------------------------- | ----------- |
| `update_recurrence`  | `PATCH accounting/recurrences/{recurrenceId}`           | Pause or resume a rule, set or clear its end date, move its day, change its amount or name. Only what is given is sent |
| `delete_recurrence`  | `DELETE accounting/recurrences/{recurrenceId}`          | Delete a rule that was never used. One with posted entries or closed months behind it is refused: pause or end it instead |
| `run_recurrence_now` | `POST accounting/recurrences/{recurrenceId}/materialize` | Post what a rule is due up to a day (today by default). Safe to repeat |

### Managing news sources

For trackItsValue administrators: where the financial news is collected from, and adding to it.
Each tool is one call to the trackItsValue financial news API, which holds the source registry,
checks every option and refuses anyone who is not an administrator; this server only checks the
shape of the arguments. These tools are offered only where `MCPAPP__TIVFINAPIBASEURL` is set.
Set it only where that API accepts the tokens this server accepts. In the Helm chart that is the
internal copy (`internal.finApiBaseUrlSecret`), whose callers hold the website's sign-in; the
copy behind the Ingress does not get it, so assistants connected from outside are not offered
these tools.

| Tool                      | API endpoint                                              | Description |
| ------------------------- | --------------------------------------------------------- | ----------- |
| `list_news_sources`       | `GET sources`                                             | Every feed and backfill site with its options, and when each feed was last read (read-only) |
| `add_news_feed`           | `POST sources/feeds`                                      | Add an RSS or Atom feed, or a publisher's news sitemap read as one (mode `news_sitemap`): id, name, address, mode, and optionally poll interval, parser, topics, ticker, terms and whether it starts switched on |
| `add_news_backfill_site`  | `POST sources/backfill-sites`                             | Register a site whose sitemaps are walked for older articles: id, site, address pattern, and optionally sitemaps, child sitemap filter and minimum words |
| `set_news_source_enabled` | `PUT sources/feeds/{id}/enabled`, `PUT sources/backfill-sites/{id}/enabled` | Switch a feed or backfill site on or off |
| `update_news_feed`        | `PATCH sources/feeds/{id}`                                | Change a feed's options (name, address, mode, poll minutes, parser, topics, ticker, terms). Only what is given changes; `clear` empties an option |
| `update_news_backfill_site` | `PATCH sources/backfill-sites/{id}`                     | Change a backfill site's options (address, address pattern, sitemaps, child sitemap filter, minimum words) the same way |
| `run_news_backfill`       | `POST sources/backfill-sites/{id}/runs`                   | Ask the collector to backfill one site for a range of days (`since`, `until`). It only starts the work; refused where no collector runs |
| `get_news_backfill_status` | `GET sources/backfill-sites/{id}/runs`                   | A site's latest backfill requests and how many queued addresses are still to be fetched |
| `delete_news_source`      | `DELETE sources/feeds/{id}`, `DELETE sources/backfill-sites/{id}` | Delete a feed or backfill site for good. One that has collected articles is refused unless `deleteArticles` is true, which also removes every article collected from it, from the search as well; a large removal carries on after the call answers |

Not covered: changing a source's other options and running a backfill.

What a user may see is decided by the trackItsValue API, not by this server. When the API
refuses a call (not signed in, a feature the user's level has not unlocked, a plan limit, or a
connection that was not granted the needed permission), the tool returns the API's reason as a
plain sentence.

## Monthly tool call allowance

Tool calls count toward a monthly allowance that depends on the user's plan. The trackItsValue
API holds the count and the limits (its `mcp-tool` usage bucket); this server knows neither.
The server asks the API whether another call is allowed (`GET usage/check?bucket=mcp-tool`) and
reports the calls that were made (`POST usage/record`), both as the signed-in user.

- When the allowance is used up, the tool does not run and the error gives the limit, the plan
  and the date the count starts again.
- A call that is refused, fails, or has a bad argument is not counted.
- `get_server_info` and `get_budget_wizard_questions` are never counted: neither calls a service nor reads the user's data.
- If the check or the report itself fails, the tool call is not affected; the failure is logged.

So that a tool call does not wait on two extra requests, the asking and reporting happen in the
background by default:

- A user's first tool call asks the API for their allowance. After that the server answers from
  memory, counting each call as it is made.
- Every few seconds a background service reports the calls made since the last report, one
  request per active user, and takes the API's answer as the new count. That is also how calls
  the user made elsewhere reach this server.
- A user close to the limit can therefore get a few calls past it before the next sync. Those
  calls are still counted, and the next sync refuses.
- When the server stops it reports what it has counted. A server that dies loses at most one
  interval of counts, in the user's favor.
- To report a user's calls after their request has ended, the server keeps that user's latest
  access token in memory until the report is made, then drops it. It is never logged or stored.

The counting is done by the usage meter in `freebyTech.Common`. Its optional settings:

| Variable                                | Default      | Purpose                                                                                     |
| --------------------------------------- | ------------ | ------------------------------------------------------------------------------------------- |
| `USAGEMETERING__SYNCMODE`               | `Background` | `Foreground` makes every tool call ask before it runs and report after, exactly, at the cost of two requests per call |
| `USAGEMETERING__COUNTERFLUSHSECONDS`    | `5`          | How often the background service reports                                                    |
| `USAGEMETERING__COUNTERCACHETTLSECONDS` | `5`          | How old an active user's count may get before it is asked for again                         |
| `USAGEMETERING__COUNTERIDLEEVICTSECONDS`| `3600`       | A user who has made no call for this long is dropped from memory                            |
| `USAGEMETERING__DEFAULTFAILMODE`        | `Open`       | `Open` lets a tool call go ahead when the allowance cannot be checked; `Closed` refuses it  |

## When a tool call fails

Every tool call gets a short reference, eight hex characters. The server:

- sends it to both trackItsValue services with every request, in the `X-Request-Id` header;
- writes a warning to its own log for each failed request: the reference, the service, the method and path, the status, how long it took, and the start of the response body;
- shows it in the error when the failure does not explain itself, for example `Reference 3f9a1c2e (budget API).`

To find out why a call failed, search this server's log for the reference. The response body is in the log only: a failing service can put internal detail in it, so it is never shown to the assistant.

A tool that changes a budget also says which step failed and what that means for the data:

| Step                    | The error starts with            | What it means                                                                                       |
| ----------------------- | -------------------------------- | --------------------------------------------------------------------------------------------------- |
| Reading from the API    | `Reading the ... failed.`        | Nothing was saved                                                                                   |
| Editing in the agent API | `Working out the change failed.` | Nothing was saved                                                                                   |
| Saving through the API  | `Saving the budget failed.`      | Refused (a 4xx): nothing was saved. A fault or no answer: unknown, so read the budget before retrying |

## Seeing where a tool call's time goes

The server can log how long each part of a tool call takes. It is off by default and is turned on per debug ID, by listing the IDs in the optional `PROFILER__DEBUGLOGGINGIDLIST` setting:

| Debug ID    | What is timed                                                                  |
| ----------- | ------------------------------------------------------------------------------ |
| `ToolCall`  | The whole tool call, including any allowance check or report made inside it    |
| `BudgetApi` | Each request to the trackItsValue API                                          |
| `AgentApi`  | Each request to the trackItsValue agent API                                    |

```
PROFILER__DEBUGLOGGINGIDLIST__0=ToolCall
PROFILER__DEBUGLOGGINGIDLIST__1=BudgetApi
PROFILER__DEBUGLOGGINGIDLIST__2=AgentApi
```

IDs match without regard to case, and `*` turns on all of them. Each timed piece of work writes one line at Information level, starting with the tool call's reference (the same one described under [When a tool call fails](#when-a-tool-call-fails)), so the lines of one call can be found together:

```
tivMcp.Api\BudgetApi -> [Profiler] 3f9a1c2e GET budgeting/templates took 118ms
tivMcp.Api\BudgetApi -> [Profiler] 3f9a1c2e GET accounting/accounts/all/2026/11 took 377ms
tivMcp.Api\BudgetApi -> [Profiler] 3f9a1c2e GET budgeting/budgets/default/2026/11 took 612ms
tivMcp.Api\AgentApi -> [Profiler] 3f9a1c2e POST budget-agent/apply-tool took 238ms
tivMcp.Api\BudgetApi -> [Profiler] 3f9a1c2e PUT budgeting/budgets took 351ms
tivMcp.Api\ToolCall -> [Profiler] 3f9a1c2e tool add_actual took 1224ms
```

The allowance requests are timed under `BudgetApi` too. A user's first tool call shows its `GET usage/check` under the tool call's reference; the background reports (`POST usage/record`) appear on their own, each sync with a reference of its own. With `USAGEMETERING__SYNCMODE=Foreground` both appear inside every tool call.

A line holds the method and path of a request, never its query string, body or the user's token. The path of a budget request includes the budget's name. `PROFILER__APPNAME` changes the name at the start of the line. The timing comes from `ProfilerService` in freebyTech.Common.

## Observability

The server can report to any [OpenTelemetry](https://opentelemetry.io/) back end (Grafana, Elastic and others) through an OpenTelemetry Collector. It is all off by default and switched by environment variables, so nothing is sent anywhere unless you configure it.

| Variable | Effect |
|---|---|
| `LOG_FORMAT=json` | Each log line is one JSON object on stdout: `timestamp`, `level`, `message`, `logger`, and `trace_id` / `span_id` when it was written during a request. Anything else, or unset, keeps the console format. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | The collector's OTLP/HTTP address, for example `http://your-otel-collector.example:4318`. When set, traces and metrics are sent there. When unset or empty, nothing is sent. |
| `OTEL_SDK_DISABLED=true` | Switches traces and metrics off whatever else is set. |
| `OTEL_SERVICE_NAME` | The name the server reports under. Default `tiv-mcp-budget`. |
| `OTEL_RESOURCE_ATTRIBUTES` | Extra attributes on everything sent, for example `deployment.environment.name=production`. |
| `OTEL_EXPORTER_OTLP_PROTOCOL` | `http/protobuf` (the default here) or `grpc`. |
| `OTEL_TRACES_SAMPLER`, `OTEL_TRACES_SAMPLER_ARG` | The SDK's standard sampling settings. By default every request is traced. |

What is sent:

- **Traces.** A span for each request to `/mcp`, a span from the MCP SDK for each MCP request (its method and, for a tool call, the tool's name), and a span for each call to the trackItsValue API and agent API. Outgoing calls carry the W3C `traceparent` header, so an API that is traced too joins the same trace. `/health` is not traced.
- **Metrics.** Request duration and count by route and status, outgoing call duration, the MCP SDK's session and operation durations, and the .NET runtime's memory, garbage collection and thread pool numbers.
- **`X-Trace-Id`.** Every traced response carries the trace's id in this header, so a failed call can be looked up by it.

What is never sent: tool arguments, tool results, access tokens, the user's id, or the query string of a URL. A unit test sends a tool call through the server with a real exporter and checks the exported data for the user's id, the token and the result.

What is sent and worth knowing about: the path of each call to the trackItsValue API, as with the timings above. The path of a budget request includes the budget's name.

Logs are not exported by OTLP. They stay on stdout for a collector or `kubectl logs` to read. The Helm chart sets `LOG_FORMAT=json` and reads the collector's address from the key `OTEL_EXPORTER_OTLP_ENDPOINT` of the `tiv-mcp-budget-secrets` secret, the secret the other settings come from. The key is optional: while the secret does not have it, nothing is sent. Adding the key and restarting the pods switches telemetry on; removing it switches it off.

## Repository layout

```
src/
  tivMcp.Api/          The MCP server
  tivMcp.Api.Tests/    Unit tests
  Dockerfile
deploy/
  tiv-mcp-budget/      Helm chart
docs/                  Operator notes, such as the Auth0 settings for refresh tokens
Jenkinsfile
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE), copyright freebyTech LLC.
