# Hostpanel ISPConfig plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A provisioning plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs hosting accounts on an ISPConfig
server. It is owned and published by Innovayse. It is an external plugin: a separate .NET class library that references only
the published `Hostpanel.Sdk` package and implements `IProvisioningPanelPlugin`.

- Plugin id: `ispconfig`, type `Provisioning`, capability `provisioningPanel`, server module `ispconfig`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.7.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

One plugin instance serves every ISPConfig server. The host sends the server with each call, and the plugin keeps no state.
A hosting account is an ISPConfig **client** with one web site. The provisioning reference of an account is the client's user
name, which the host chooses before the first create. The package is a **main client template**, matched by its name.

Every operation opens one session on the server (`login`) and ends it (`logout`) on every path: success, refusal, failure and
cancellation. The sign out runs on its own ten second limit, so a cancelled call still releases its session, and a sign out
that fails never hides the outcome of the work.

A client is found in two calls, because `client_get_by_username` answers the `sys_user` row of the login, not the client:
the plugin takes only the client number from that row and reads the client record (lock state, main template, web server)
with `client_get`. A login that belongs to no client, such as the panel's own administrator, has client number 0 and is
treated as no client. Both limits run on the injected clock: the sign out limit, and a 60 second limit on reading the body
of an answer, counted from the moment the headers arrived. A body that stops arriving ends as a `TimedOut` failure, not a
cancellation, unless the caller cancelled.

| Host operation | ISPConfig remote function | Notes |
|---|---|---|
| Create account | `client_get_by_username`, `client_get`, `client_templates_get_all`, `client_add`, `sites_web_domain_add` | The user name, password, domain, package, e-mail address and client name are checked first. A client that already holds the user name is answered `AlreadyApplied` with its domain and is never created again; one that has no site (a create that stopped half way) gets its site and is then answered `AlreadyApplied`. The package is looked at only when the client is new, so a package that has left the list cannot turn a repeat into a refusal. A client without a usable e-mail address is refused, because an invented address would be put on a real account. If the site is refused, the client this very call made is deleted again. |
| Suspend, unsuspend | `client_get_by_username`, `client_get`, `client_update` with `locked` | The state is read first and written only when it differs. A refused write is followed by a second read: if the state is reached, the answer is `AlreadyApplied`. |
| Terminate | `client_get_by_username`, `client_get`, `client_delete_everything` | A client that is gone is `AlreadyApplied`, also when the delete is refused and a read then finds nothing. A refused delete of a client that is still there is `Refused`. |
| Change package | `client_get_by_username`, `client_get`, `client_templates_get_all`, `client_update` with `template_master` | Only main templates count. A client already on the package is `AlreadyApplied`. |
| Change password | `client_get_by_username`, `client_get`, `client_update` with `password` | |
| Single sign on | none | `NotSupported`: ISPConfig's remote API has no function that issues a sign in link. Nothing is sent. |
| Usage | none | `NotSupported`: no usage reading of the remote API is relied on. Nothing is sent. |
| Test connection | `login`, `client_get_all`, `logout` | Never throws for a panel that cannot be reached. The version is not reported. |
| List accounts | `client_get_all`, `client_templates_get_all`, `client_get` | Pages of 50 in client number order; the cursor is the number of the last client of the page. A client that vanished since the listing is left out. The domain is not read, so it is reported as unknown. |

Every call is one `POST` of a JSON body to `/remote/json.php?<function>`. The query string is the function name and
nothing else, so no password, session id or account name is ever in an address. The members of a body carry the names of
the PHP function's parameters (`session_id` first), because the panel's JSON server reads each parameter of the function
from the body by its name; the order of the members does not matter, and a parameter that is missing reaches the
function as null. All calls go through the host's `IPanelTransport`; the plugin never creates its own `HttpClient`. An
answer is read through a size cap of 8 MiB, by its announced length and while it is read.

### Outcomes

A refusal is an outcome only when the panel clearly and finally refused. Refusal reasons come from the plugin's own
checks of its input and from the kind of fault the panel reports. The panel's JSON server gives every fault the code
`remote_fault` and the text of the fault in `message` (see Faults below), so the plugin places a fault only by the fixed
texts of the panel's source and never by the rest of a text that can echo what the caller sent. A text it does not know
is not a refusal.

- Input the panel would misread is refused before any request: control characters, lone surrogates, U+FFFE and U+FFFF in a
  user name, password, domain, package, e-mail address or client name, and values of the wrong shape, each with its reason
  (`UsernameInvalid`, `PasswordRejected`, `DomainInvalid`, `PackageUnknown`, and `Other` for the e-mail address and the name).
- A function the remote user may not call is `AccessDenied`: the remote user is valid but may not call it.
- A write the panel's validation rejects is `PasswordRejected` for a password change, `PackageUnknown` for a package
  change and `Other` for everything else, because a write that changes many fields cannot say which one was refused.
- A server with no remote user, no password or an unusable address or port throws `IspConfigNotConfiguredException`; a sign in
  the panel refuses, or HTTP 401 or 403, throws `IspConfigAccessRejectedException`. Neither is a refusal for one account. The
  connection test reports them as `NotConfigured` and `AuthenticationFailed`.
- Everything else that leaves the outcome open (the panel cannot be reached or the connection breaks, the headers or the
  body do not arrive in time, the answer comes from another scheme, host or port, the panel answers an HTTP error or
  something that is not its remote API, the answer is too long, or the panel answers a fault the plugin does not know)
  throws `IspConfigApiException`, so the host retries. Its `Failure` is `Transport`, `TimedOut`, `UnexpectedHost`,
  `HttpStatus`, `NotAnApiReply`, `ReplyTooLarge`, `UnrecognisedFault` or `Inconsistent`. The message names the kind of
  failure and the HTTP status and nothing of the answer, and the exception has no inner exception, because the fault
  behind it can name the address.

Only `HttpRequestException` and `IOException` count as a transport failure. A cancellation the caller did not ask for (the
transport's own timeout) is `TimedOut`; one the caller asked for passes through as a cancellation. Any other exception is a
defect and is not caught.

### Faults

The remote functions of ISPConfig report a refusal by raising a fault with a code of its own, such as `no_client_found`.
The panel's JSON server (`json_handler.inc.php`) drops that code and has done so since it was written: it answers every
fault as `{"code": "remote_fault", "message": "<text of the fault>", "response": false}`. The text is the only sign of
which fault it was. The plugin reads `ok` as a call that ran, `remote_fault` as a fault to place by its text, and any
other code (`invalid_method`, `invalid_data`) as a fault it cannot place. It places four kinds of text, all taken from
the ISPConfig 3.2 source:

- `You do not have the permissions to access this function.`: the remote user may not call the function
  (`AccessDenied`).
- `The login failed. Username or password wrong.` and `The login is not allowed from <address>` (the address follows),
  believed only from `login`: the sign in is refused, which throws `IspConfigAccessRejectedException`.
- `There is no user account for this user name.`, believed only from `client_get_by_username`: no login of that name,
  so no client.
- A report of the panel's validation, believed only from `client_add`, `client_update` and `sites_web_domain_add`. The
  panel builds it as lines of the form `<text><br />` plus a carriage return and a line feed, and the client add appends
  `Duplicate username<br />` without them. Only a text of exactly that shape is a rejected write (the refusal reasons
  above); the text is not trimmed, so white space, an empty line or markup inside a line makes it unknown.

Every other text throws `IspConfigApiException` with `UnrecognisedFault`, and the host retries. The sentences are
compared exactly (ordinal, no trimming; the only prefix is the address of the sign in sentence) and the text is never
kept, logged or put in an exception, because it can echo what the caller sent.

### A repeated create

`client_add` for a user name that a login already holds is rejected by the panel and nothing is written: the client form
checks that the user name is unique and `klientadd` adds a check of `sys_user`, so the last line of the report is
`Duplicate username<br />`. The check covers every login, also one that belongs to no client, such as the panel's own
administrator. The plugin does not depend on that answer to make a repeat safe. It looks the user name up first and
answers `AlreadyApplied` for a client it finds, finishing a client that has no site. The rejection is met only when the
lookup found no client: a concurrent create won in between, or the user name belongs to a login without a client. The
plugin then looks the user name up once more, answers from the client it finds, and otherwise refuses with `Other`.

Other faults the ISPConfig source raises are named below by their own codes, which the JSON server does not send. The
plugin does not place them, so each throws:

- `no_group_found` from `client_get_groupid`, for a client that has no group. Listing the domains of that client throws.
- `error_user_too_many_logins`, `user_regex_error` and `password_length_error` from the client login function. The plugin
  does not call that function, so it does not expect them, and one would throw.
- `session_does_not_exist`, `session_id_empty`, `maintenance_mode`, `database_error`, `login_username_empty`,
  `login_password_empty` and `client_login_failed` from the remote API's core. An expired session or a panel in maintenance
  throws, so the host retries later.

## Credentials

The host server record supplies the ISPConfig **remote user** in its user name and that remote user's **password** in its
**API token**. Create the remote user under System, Remote Users, and allow it the function groups the plugin calls: client
functions, client template functions and web domain functions. Leave the port empty for 8080. The panel is reached over HTTPS
when the server's SSL setting is on.

The remote user needs these functions: `client_get_by_username`, `client_get`, `client_get_all`, `client_get_groupid`,
`client_templates_get_all`, `client_add`, `client_update`, `client_delete_everything`, `sites_web_domain_get` and
`sites_web_domain_add`. The panel checks `client_get_groupid` against the permission `client_get_id`
(`remote.d/client.inc.php`), so the remote user needs `client_get_id` as well.

## Settings

None. Everything the plugin needs arrives with the server.

## Assumptions to verify against a real ISPConfig

The tests run against a fake panel written from the ISPConfig 3.2 source, not against a real one. What the source
settles is stated above (faults, a repeated create, argument names, the permission of `client_get_groupid`). Check the
rest on a test server before the first release:

- ISPConfig's remote API has no function that issues a sign in link and none that reports a client's usage in a form the
  plugin relies on, which is why single sign on and usage answer `NotSupported`.
- The answer of every function is the envelope `{"code": "...", "message": "...", "response": ...}`, and `code` is `ok`
  for a call that ran.
- The texts of Faults above are those of the 3.2 source. A panel of another release, or a patched one, may word them
  differently, and its faults then throw instead of being answered. The text the create depends on is the one of a user
  name that no login holds: if it differed, the create of a new account would throw, so check it first. Likewise, a
  validation report that does not have exactly the shape above would throw instead of being refused. The shape is
  taken from the source; no list of the keys a `client_add` can report was available.
- `client_get_by_username` answers the `sys_user` row of the login (it holds `client_id` and the login's own columns,
  and none of the client's `locked`, `template_master` or `default_webserver`), as the ISPConfig source shows
  (`remote.d/client.inc.php`). `client_get` answers the client record with those fields. For a user name the panel does
  not hold, `client_get_by_username` raises the fault of Faults above; for a number the panel does not hold,
  `client_get` raises nothing and answers an empty value. The plugin reads `false`, `null`, an empty list and an empty
  text as no client. Numbers arrive as text or as JSON numbers; both are read.
- `client_get_all` answers a list of client numbers.
- `client_templates_get_all` answers a list of records with `template_id`, `template_name` and `template_type` (`m` for a
  main template, `a` for an additional one).
- `client_add` takes `reseller_id` 0 and the fields `contact_name`, `email`, `username`, `password`, `language`, `usertheme`,
  `template_master` and `template_additional`, applies the limits of the main template to the new client, and answers the new
  client's number.
- `client_update` changes only the fields it is given (`locked`, `password`, `template_master`), and `locked` set to `y` locks
  the client together with its sites, which is what a suspend needs.
- `client_delete_everything` deletes the client with its sites, mailboxes and other records. The plain `client_delete` is not
  used because terminate promises the removal of the account's data.
- A new client's `default_webserver` is the web server its first site belongs on, and `sites_web_domain_add` accepts the field
  set the plugin sends (`server_id`, `ip_address`, `domain`, `type` `vhost`, `vhost_type` `name`, quotas of `-1`, `php`, `ssl`
  `n` and the flags in `IspConfigFields`).
- `client_get_groupid` answers the group number that owns a client's records, and `sites_web_domain_get` with the filter
  `{"sys_groupid": ..., "type": "vhost"}` answers the matching sites as a list of records with a `domain`.
- ISPConfig keeps the number of a template on a client, not its name. A package change therefore reads the template list to
  turn the name into a number before it compares, so a repeat after the template was deleted from the list cannot be told
  apart from a request for an unknown package, and is answered `PackageUnknown`.

## Self signed certificates

The plugin reaches the panel only through the `HttpClient` that the host's `IPanelTransport` creates for the server, and
that client validates the server certificate against the system trust store. ISPConfig installs with a self signed
certificate by default. Whether to trust one is the operator's decision, made per server: turn on the setting "accept a
self signed certificate" for the ISPConfig server in Hostpanel. The host then trusts the certificate of that one host
name and port and of nothing else, and the plugin never builds a client of its own to get around the check. With the
setting off, a panel must serve a certificate that the host trusts, for example one from a public authority. This needs
a host of 3.7.0 or later, which `minHostVersion` in `plugin.json` states. Plain HTTP works when the server's SSL
setting is off, but it sends the remote user's password in clear text and is for tests only.

## Gaps in the host

The plugin is built to the SDK contract. As of the Hostpanel checkout this was written against, the host cannot yet run it:

- `PluginActivator.CapabilityContracts` does not know `provisioningPanel`, so a plugin that lists it is left out as
  `CapabilityNotImplemented`.
- The host has no `IPanelTransport` implementation registered.
- `ProvisioningProviderFactory` and `ServerConnectionTester` do not look for plugin panels, and `ServerModule` is a fixed enum
  with no ISPConfig value that is mapped to the plugin's `serverModules` ids.
- `PanelServerConnection` has no password member, so the remote user's password must be put in the API token field.

## Development

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

The marketplace pictures in `screenshots/` are rendered from the SVG sources in `design/`.

Read `rules/` before changing anything. Releases are described in `rules/plugin.md`.

## Brand assets

The ISPConfig name and logo belong to their owner and are used here only to identify the integration. The logo is the one the
ISPConfig website serves: https://www.ispconfig.org/assets/img/logo-mark-512.png (the mark in the page header and favicon, a
512 by 512 PNG). The website offers no SVG version of it.

- `src/Innovayse.Hostpanel.Plugins.IspConfig/assets/icon.png` is that file, byte for byte, as the plugin icon named by `icon`
  in `plugin.json`.
- The SVG sources in `design/` embed the same PNG unaltered. The cover and the screenshots (1600 by 1000, rendered to WebP)
  show it on a light ground with clear space around it. The word "ISPConfig" beside it is plain text, not a drawn logo.
