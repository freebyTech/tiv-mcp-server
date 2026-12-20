# Changelog

All notable changes to this project are recorded here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Fixed

- `add_actual` and `add_actuals` now tell assistants to leave `accountLinkId` and `accountCategoryLinkId` empty unless the transaction uses a different account than the default. Passing the default account's ids made the trackItsValue API post a mirrored pair of entries in that account; the API and the agent API now also ignore such ids.

### Changed

- Tool calls no longer wait on the monthly allowance. The server now counts calls in memory and syncs with the trackItsValue API in the background (every 5 seconds, one request per active user), using the usage meter in `freebyTech.Common` 1.4.49.1209. Before, every tool call made a `GET usage/check` and a `POST usage/record`, which took most of a simple call's time. A user at the limit can get a few calls past it before the next sync; those calls are still counted. `USAGEMETERING__SYNCMODE=Foreground` restores the exact, per-call behavior.

### Added

- Holdings, read-only: `get_holdings_overview` (optionally as of a day), `get_holdings_for_month`, `get_account_holdings`, `list_watched_holdings`, `list_holding_sales`, `get_holding_sale_lines`, `list_holdings_tax_years`, `get_holdings_tax_summary` and `get_account_holdings_journal`. Each calls one `tracking/holdings` endpoint of the trackItsValue API and returns its JSON unchanged; the API's asset tracking level applies.
- `MCPAPP__STSADDITIONALAUDIENCES`, empty by default: further audiences whose tokens are accepted, for a first-party service that calls the tools with the token a user got by signing in to the website. Without it nothing changes: only tokens issued for this server are accepted. The protected resource metadata still names only this server's audience.
- Observability, off by default. With `OTEL_EXPORTER_OTLP_ENDPOINT` set, the server sends traces and metrics by OTLP to an OpenTelemetry Collector: a span per request and per MCP request (with the tool's name), a span per call to the trackItsValue services with `traceparent` passed on, and request, MCP and runtime metrics. `LOG_FORMAT=json` writes each log line as one JSON object with `trace_id` and `span_id`. Traced responses carry `X-Trace-Id`. No tool arguments, results, tokens or user ids are sent. The Helm chart gains an `observability` block. See the README, "Observability".
- Optional timings in the log, off by default. Listing the debug IDs `ToolCall`, `BudgetApi` or `AgentApi` in `PROFILER__DEBUGLOGGINGIDLIST` logs how long the whole tool call and each request to the two trackItsValue services took, each line starting with the tool call's reference. Uses `ProfilerService` from freebyTech.Common 1.4.46.
- More of what the website's budget page does: `move_actual`, `set_actual_account`, `set_item_account`, `reorder_category`, `reorder_item`, cash withdrawals (`isCashWithdrawal` on `add_actual` and `add_actuals`), and `set_budget_prediction`, `close_budget`, `reopen_budget` and `delete_budget`, which each make the one API call the website makes. `ITivApiClient` gained `DeleteJsonAsync`.
- Account management, following the website's account page. `IAccountEditor` gets the month's accounts, has the agent API apply an account tool and saves the result with `PUT accounting/accounts`. Tools: `list_account_options`, `create_account`, `rename_account`, `remove_account`, `add_account_category`, `rename_account_category`, `add_account_transaction`, `update_account_transaction`, `delete_account_transaction`, `set_account_transaction_verified`, `combine_account_transactions`, `separate_account_transactions`, `transfer_between_accounts`, `set_account_balance`, `get_months_status`, `close_account_month` and `reopen_account_month`. `get_accounts_summary` now shows each transaction's direction, account transfers and combinations.
- Combined transactions, the website's Split and Combine: several budget transactions that are one line on the bank or card statement. `split_actual` divides a transaction between items, `combine_actuals` combines transactions already recorded or extends a combination, `separate_actuals` takes transactions out of one, and `add_actuals` takes `combined` to record new transactions already combined. `get_budget_summary` marks the members of a combination with the same `[combined:...]` tag. The agent API applies the website's rules (one account, one date, one payment type). Combining transactions entered directly in an account is not covered yet.
- Solution scaffold: `tivMcp.Api` (ASP.NET Core, .NET 10, official MCP C# SDK) and `tivMcp.Api.Tests` (xUnit).
- Streamable HTTP MCP endpoint at `/mcp` and an unauthenticated `/health` probe.
- `get_server_info` tool for confirming a connection.
- Required `MCPAPP__*` configuration with fail-fast validation and no built-in defaults.
- Sign-in: the server is an OAuth protected resource. `/mcp` requires a bearer token issued by the configured authority for this server's own audience; unauthenticated calls are challenged with the protected resource metadata location.
- OAuth protected resource metadata at `/.well-known/oauth-protected-resource/mcp`, advertising the `data:read` and `data:write` scopes.
- `IUserTokenSource`, the single place that decides which token is sent to the trackItsValue API (currently the caller's own validated token).
- Read-only tools, each a pass-through to one trackItsValue API endpoint that returns the API's JSON unchanged: `list_budgets`, `get_budget`, `list_accounts`, `get_accounts_overview`, `get_user_status` and `get_total_wealth_outlook`.
- `ITivApiClient`, the one client tools use to call the trackItsValue API as the signed-in user.
- Refusals from the API (401, 402, 403, 404, 429 and server faults) are returned as clear tool errors that carry the API's own reason, without leaking server detail.
- Summary tools `get_budget_summary` and `get_accounts_summary`: each gets the API's JSON, hands it unchanged to the trackItsValue agent API and returns the short text summary it writes.
- `ITivAgentApiClient`, the one client tools use to call the trackItsValue agent API as the signed-in user, and the required `MCPAPP__TIVAGENTAPIBASEURL` setting.
- Budget editing tools that mirror the agent API's tools by name and arguments: `add_actual`, `update_actual`, `delete_actual`, `add_item`, `update_item`, `delete_item`, `add_category`, `update_category`, `delete_category`, `move_budget`, `update_estimates`, `rectify_item`, `rectify_category`, `rectify_budget` and the read-only `get_available_accounts`. The agent API applies the change and the trackItsValue API saves it; nothing is saved when either refuses.
- `includeTemplates` option on `get_budget_summary`, to list the category and item templates before adding one.
- When the API rejects a request as invalid (400), the tool error now names the fields and what is wrong with them.
- `get_accounts_summary` asks the agent API to leave out the template names and ids, roughly halving the summary.
- `get_accounts_summary` asks for the agent API's compact form: closed accounts at $0.00 all month with no transactions are counted, not listed, and an unchanged fund takes one line. Open accounts are always listed.
- `create_budget`: creates a month's budget as a copy of an earlier month (by default the month before), without its transactions, through the API's copy-budget endpoint.
- `add_actuals`: records up to 50 transactions in one month in a single call. The agent API applies them all or none and the budget is saved once.
- Optional `category` and `item` on `get_budget_summary`, to get one part of the budget with its totals instead of all of it.
- `list_trend_items` and `get_item_trends`: follow budget items across months through the API's price trending endpoints, which need level 4.
- Traceable failures. Every tool call gets a short reference that is sent to both trackItsValue services as `X-Request-Id`, written to this server's log with the failed call's method, path, status, duration and body, and shown in the error when the failure does not explain itself. Errors from a budget change now say which step failed (reading the budget, working out the change, or saving) and whether anything was saved; a save that faulted or got no answer warns that it may have gone through. Gateway errors (502, 504), a busy service (503) and a timeout each have their own wording.
- Server instructions, sent to an assistant when it connects: which tools to prefer, and how to read a failure (what 'Nothing was saved' and 'The save may or may not have gone through' mean, and to pass a reference on to the user). Every tool that saves a budget edit repeats the check-before-retrying advice, `add_actual` points to `add_actuals`, and the no-budget error points to `create_budget`.
- `verify_account_transactions`: marks one account's transactions in one month as verified or not verified, for the whole month or the 1st through a given day, through the API's verify-transactions endpoint. It has a dry run, reports what is left in the month and in earlier months, and is safe to repeat.
- Monthly tool call allowance. Before a tool runs, the server asks the trackItsValue API whether the user's plan allows another call, and after a tool succeeds it reports the call; the limits and the count live in the API. A used-up allowance is a tool error that gives the limit, the plan and the reset date. Failed calls and `get_server_info` are not counted.
- Dockerfile (runs unit tests during the image build), Jenkinsfile and Helm chart.
- Refresh tokens. The protected resource metadata now also lists `offline_access`, so assistants ask Auth0 for a refresh token. They then stay signed in when their access token expires instead of having to sign in again. Refresh and rotation happen between the assistant and Auth0; this server never sees a refresh token. The Auth0 settings this needs (Allow Offline Access, the refresh token grant, rotation and lifetimes) are in `docs/AUTH0-REFRESH-TOKENS.md`.
