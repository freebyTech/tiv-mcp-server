# Auth0 settings for refresh tokens

Assistants (Claude, ChatGPT and other MCP clients) lose their sign-in when their access token expires, because they have no refresh token to get a new one with. The server now lists `offline_access` in its protected resource metadata, so assistants ask Auth0 for one. Auth0 also has to be allowed to issue it. These steps do that.

They are done by hand in the Auth0 Dashboard; nothing in this repository changes a tenant. Repeat them for each environment's MCP API (production, beta, local development) and for the applications that sign in to it.

Make the changes before deploying the server version that publishes `offline_access`. Auth0's documentation does not say what happens when an assistant asks for `offline_access` and the API does not allow it (most likely no refresh token is issued, but that is not confirmed). Changing Auth0 first means that case never comes up.

Refresh tokens pass between the assistant and Auth0 only. This server never receives one: it has no token, authorize or registration endpoint, and the assistant uses Auth0's directly. Rotation is therefore entirely between the assistant and Auth0, and nothing here can log, keep or replay a refresh token.

Values were checked against Auth0's documentation in December 2026. Where the documentation does not say something, this page says so.

## 1. Allow offline access on the MCP API

**Applications > APIs >** the MCP API (its identifier is the value of `MCPAPP__STSAUDIENCE`) **> Settings > Access Settings > Allow Offline Access**: on. Save.

Auth0: "Enable this setting to allow applications to ask for refresh tokens ... for the API." Without it, no assistant gets a refresh token, however it asks.

## 2. Allow the refresh token grant on each application

For each application an assistant signs in with (the ones registered by hand under "Auth0 setup" in the README):

**Applications > Applications >** the application **> Settings >** scroll to the bottom **> Advanced Settings** (Show Advanced Settings) **> Grant Types**: tick the refresh token grant (`refresh_token`). Save Changes.

Single Page and Native applications have it by default, so this is usually a check rather than a change. Without it, a refresh fails with `Grant type 'refresh_token' not allowed for the client`.

## 3. Turn on refresh token rotation

Same application, **Settings > Refresh Token Rotation**:

| Setting                         | Value                 |
| ------------------------------- | --------------------- |
| Allow Refresh Token Rotation    | On                    |
| Rotation Overlap Period         | `10` (seconds)        |

Save Changes.

With rotation, every refresh returns a new refresh token and the old one stops working. If an old token is used again after the overlap period, Auth0 treats it as stolen: it revokes every refresh token issued since, together with the grant, and the user has to sign in again. The MCP specification (2025-06-18 and 2025-11-25) requires rotation for public clients: "For public clients, authorization servers MUST rotate refresh tokens as described in OAuth 2.1 Section 4.3.1." Assistants registered without a client secret, as the README describes, are public clients.

**Why a 10 second overlap.** During the overlap period, Auth0 still accepts the previous token and issues a new one, without reuse detection. That covers an assistant that retries a refresh whose response was lost, or that sends two refreshes at once when several tool calls hit an expired token together. Without an overlap (Auth0's default is none), either case revokes the whole family and signs the user out. Ten seconds is enough for a retry or a burst of parallel calls. A longer window would let a stolen previous token work for longer. Only the previous token is accepted, never older ones.

## 4. Set the refresh token lifetimes

Same application, **Settings > Refresh Token Expiration**:

| Setting                              | Value                          |
| ------------------------------------ | ------------------------------ |
| Set Idle Refresh Token Lifetime      | On                             |
| Idle Refresh Token Lifetime          | `1209600` seconds (14 days)    |
| Set Maximum Refresh Token Lifetime   | On                             |
| Maximum Refresh Token Lifetime       | `2592000` seconds (30 days)    |

Save Changes. The idle lifetime is the inactivity limit and the maximum lifetime is the absolute limit. With rotation on, Auth0 requires a lifetime to be set, and the idle lifetime cannot be longer than the maximum.

**Why these values.** Together they keep an assistant signed in for up to 30 days after sign-in, as long as it is used at least once every 14 days. Both are comfortably more than a week.

- **Idle, 14 days.** The idle clock restarts every time the assistant exchanges its refresh token. An assistant exchanges it only when it needs a new access token, so roughly once a day with the 24 hour access token, and only on days it is used. A user who comes back after a week away is still signed in. Anything under about 8 days would sign out someone who uses the assistant once a week. After two weeks unused, the user signs in again, which limits what a token left behind on a forgotten connection is good for.
- **Maximum, 30 days.** This is Auth0's own default when rotation is on: "The default refresh token expiration period, when Refresh Token Rotation is enabled, is 30 days (2,592,000 seconds)." It is counted from when the token was issued: "The lifetime does not extend when tokens are rotated." So everyone signs in again at least once a month, and a stolen token family stops working within 30 days at the latest.

If you want it tighter, an idle lifetime of 8 days and a maximum of 14 days still meets the one-week goal. Auth0 allows up to 31,557,600 seconds (1 year) for either value.

## 5. Leave the access token lifetime alone

**Applications > APIs >** the MCP API **> Settings**, **Maximum Access Token Lifetime (Seconds)**. The default is `86400` (24 hours).

Do not raise it to keep people signed in; that is what the refresh token is for, and an access token cannot be revoked once issued. Once refresh tokens work for every assistant you use, you could lower it, since a shorter-lived access token limits what a leaked one can do. Note that this server accepts an access token for up to five minutes after it expires (clock skew).

## 6. Reconnect each assistant once

Connections made before these changes have no refresh token. In each assistant, remove the trackItsValue connector and add it again, or sign out of it and back in. It then signs in again, asks for `offline_access` and gets a refresh token.

A consent screen may appear at that sign-in. `offline_access` is new, Auth0 always asks for consent for third-party applications, and some clients add `prompt=consent` whenever they ask for `offline_access`.

## 7. Dynamically registered clients

This applies to assistants that register themselves with Auth0 instead of using an application registered by hand. The hosted server's tenant has Client ID Metadata Documents (CIMD) with dynamic registration turned on, as the README's "Auth0 setup" describes; Dynamic Client Registration (DCR) is off. Both kinds of application are third-party applications, so the points below about grants, connections and API access apply to both.

- **Turning DCR on:** **Settings > Advanced > Dynamic Client Registration (DCR)**. It is off by default. Auth0 warns that when it is open, "anyone will be able to create applications in your tenant without a token."
- **What such an application gets:** it is a third-party application with a client ID starting `tpc_`. It must use PKCE, and it can use only the `authorization_code` and `refresh_token` grants. The grant types the assistant asks for when it registers are filtered down to those two, so check that the application ended up with the refresh token grant (below). Auth0: "SPA and Native third-party applications have refresh token rotation enabled by default." Non-expiring refresh tokens and an unlimited idle lifetime are not available to them.
- **Its lifetimes:** Auth0's documentation does not say which lifetimes a dynamically registered application gets, or whether they can be changed afterwards. It says only that admins can adjust rotation, overlap and lifetimes for manually created third-party applications. After an assistant registers, open its `tpc_` application under **Applications > Applications**. Check that the refresh token grant is ticked (step 2), and set the values from steps 3 and 4 if the Dashboard lets you.
- **Step 1 applies to them too:** Allow Offline Access on the MCP API.
- **Sign-in connections:** third-party applications can use only domain-level connections. Auth0 explains that "dynamically registered clients cannot be individually mapped to connections at creation time." For every connection your users sign in with (the database connection and any social ones such as Google): **Authentication >** Database, Social or Enterprise **>** the connection **> Settings >** Advanced section **> Promote Connection to Domain Level**: on. Save Changes.
- **Access to the MCP API:** on **Applications > APIs >** the MCP API **> Settings**, the **Application Access Policy** decides user-delegated access (No apps allowed, Per-app authorization, All apps allowed). Third-party applications also need a grant even when all apps are allowed. Set it with **Default Permissions for Third-Party Applications** on the same tab, granting `data:read` and `data:write`. Auth0: "Without default permissions, DCR clients will not be able to access any API." `offline_access` is not an API permission and needs nothing here.
- **Resource Parameter Compatibility Profile:** **Settings > Advanced**. It is already required by the README's setup. It lets Auth0 take the MCP API from the `resource` parameter assistants send, and Auth0 lists the refresh token grant among the flows it covers, so a refreshed token is still for the MCP API. Auth0's MCP guide turns on **Include Issuer in Authorization Responses** on the same page at the same time.
- **Client ID Metadata Documents:** **Settings > Advanced > Client ID Metadata Document Registration**. Turn on **CIMD with Dynamic Registration** beneath it so an assistant can register itself; Auth0 marks that switch Early Access and allows up to 500 such applications in a tenant. This is the newer alternative to DCR. The current MCP specification (2026-07-28) deprecates DCR in favor of it, and Auth0 recommends it for production MCP deployments. Such an application's client ID is the web address of its metadata document, it is limited to `authorization_code` and `refresh_token`, and sign-in through it fails while the tenant has active Rules. It is not needed for refresh tokens.

## Settings that need no change

- **Enable Application Connections** (**Settings > Advanced**): "When enabled, all current connections will be enabled for any new application that is created." Auth0's recommended settings turn it off. It is not what lets a dynamically registered application sign users in (domain-level connections are), and it has nothing to do with refresh tokens.
- **Default Directory** and **Default Audience** (**Settings > General > API Authorization Settings**): Default Directory is the default connection for the password grant. Default Audience makes Auth0 issue tokens for that API across the tenant when a request names none, and Auth0 warns it "might result in breaking changes". Neither is needed for refresh tokens, and assistants name the MCP API with the `resource` parameter. Leave both as they are.
- The tenant's other applications (the website, the default application) are not involved.

## Checking that it works

1. The metadata lists the scope. `https://<mcp host>/.well-known/oauth-protected-resource/mcp` has `"offline_access"` in `scopes_supported`.
2. Reconnect an assistant (step 6). Then, after its access token has expired, use a tool again. With the default lifetime that is the next day, more than 24 hours and 5 minutes after signing in. It should work with no sign-in prompt.
3. To avoid waiting a day, lower the beta MCP API's Maximum Access Token Lifetime to `600` for the test and reconnect the assistant. Wait at least 16 minutes (10 minutes of lifetime, 5 minutes of clock skew, and a margin), use a tool, and then put the lifetime back.
4. In **Monitoring > Logs**, the refresh shows up as an exchange of a refresh token for an access token for that application. A failed exchange with the code `ferrt` is reuse detection: the assistant used an old refresh token outside the overlap period, and that sign-in was revoked.
5. To sign an assistant out on purpose: **User Management > Users >** the user **> Authorized Applications > Revoke** next to the application.

## If an assistant is still signed out

- **Signed out when the access token expires:** no refresh token was issued. Check step 1 and step 2, and that the assistant was reconnected after the change. Some assistants may not ask for `offline_access` at all; that is the assistant's behavior and cannot be fixed here.
- **Signed out at odd times, with `ferrt` in the logs:** the assistant is reusing an older refresh token. A slightly longer Rotation Overlap Period can absorb timing problems. An assistant that never keeps the newest refresh token will keep failing, whatever the setting.
- **Signed out after 14 idle days or 30 days:** that is the lifetimes from step 4 working as intended.
- Auth0 keeps at most 200 active refresh tokens per user per application. When there are more, it revokes the oldest. Reconnecting often can reach this, but normal use will not.
