# Hostpanel ISPConfig plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A provisioning plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs hosting accounts on an ISPConfig
server. It is owned and published by Innovayse. It is an external plugin: a separate .NET class library that references only
the published `Hostpanel.Sdk` package and implements `IProvisioningPanelPlugin`.

- Plugin id: `ispconfig`, type `Provisioning`, capabilities `provisioningPanel`, `provisioningPanelLogin` and `provisioningPanelPackages`, server module
  `ispconfig`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Host: Hostpanel 0.12.0 or later, the first release that ships SDK 3.19.0 (`minHostVersion` 0.12.0, `sdkPackageVersion` 3.19.0 in the manifest).
- Supported panel: the ISPConfig 3.2 line, whose source the argument names and the fault texts were written from. Other
  releases are not tested: a fault whose text differs is thrown, not answered (see Faults).
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

One plugin instance serves every ISPConfig server. The host sends the server with each call, and the plugin keeps no state.
A hosting account is an ISPConfig **client** with one web site. The provisioning reference of an account is the client's user
name, which the host chooses before the first create. The package is a **main client template**, matched by its name.

The product can refine the site and the client through the product options of a create (see Product options).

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
| Login details | `client_get_by_username`, `client_get`, `client_get_groupid`, `sites_web_domain_get` | The client's user name, the first site of the account, the server's address and the address of the panel's login page, with no password: ISPConfig never reveals one. An unknown client is `NotFound`. |
| Single sign on | none | `NotSupported`: ISPConfig's remote API has no function that issues a sign in link. Nothing is sent. |
| Usage | `client_get_by_username`, `client_get`, `quota_get_by_user`, `trafficquota_get_by_user` | Summed over the client's web sites and reported in bytes. Disk used is the `used` figure of the panel's monitor, which `quota_get_by_user` gives in kilobytes (the panel's own screen turns it into KB and MB the same way); the traffic of the current month is `this_month` of `trafficquota_get_by_user`, in bytes. Limits are the sites' `hd_quota` and `traffic_quota` in megabytes; a site without a cap (-1) leaves the limit out, because the account is then not capped. A disk the monitor has not measured yet is not reported. |
| Test connection | `login`, `client_get_all`, `server_get_app_version`, `logout` | Never throws for a panel that cannot be reached. The version comes from the same session; a remote user that may not read it (permission `server_get`) still connects, without a version. |
| List packages | `client_templates_get_all` | The main templates with the limits they carry: disk and traffic quota (megabytes, reported in bytes), mailboxes, databases and web sites. A limit of -1 is left out. A name used by two templates is listed once, as the create picks the first. |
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
`sites_web_domain_add`, plus `quota_get_by_user`, `trafficquota_get_by_user` and `server_get_app_version` (permission `server_get`) for usage and the version. The panel checks `client_get_groupid` against the permission `client_get_id`
(`remote.d/client.inc.php`), so the remote user needs `client_get_id` as well.

## Settings and product options

The plugin has no settings of its own: the server and its credentials arrive with each call. What differs per product
arrives as the product options of a create, all optional, and is validated before any request (an unusable value refuses
the create with `Other` and sends nothing):

| Option | Meaning | Default |
|---|---|---|
| `diskQuotaMb` | disk quota of the site in megabytes, or `-1` | `-1` (the client template limits) |
| `trafficQuotaMb` | monthly traffic quota of the site in megabytes, or `-1` | `-1` |
| `ipAddress` | `*` or one IP address the site listens on | `*` |
| `php` | `y` or `n` | `y` |
| `letsEncrypt` | `y` asks for a Let's Encrypt certificate and switches TLS on, `n` | `n` |
| `language` | panel language of the client, two lower case letters | `en` |
| `theme` | panel theme of the client | `default` |
| `webServerId` | web server the site is placed on | the client's default web server |
| `resellerId` | number of the reseller client the new client is placed under | none |

The other site fields (CGI, SSI, suexec, error documents, the `www` alias) are fixed documented values in
`IspConfigFields` and `IspConfigSession`.

## Assumptions to verify against a real ISPConfig

The tests run against a fake panel written from the ISPConfig 3.2 source, not against a real one. What the source
settles is stated above (faults, a repeated create, argument names, the permission of `client_get_groupid`). Check the
rest on a test server before the first release:

- ISPConfig's remote API has no function that issues a sign in link, which is why single sign on answers `NotSupported`.
- `quota_get_by_user` answers one record per site (the site row with `used`, `soft`, `hard` and `files` of the monitor added;
  `used` in kilobytes) and `trafficquota_get_by_user` answers a record per host name with `this_month` in bytes; both read
  from the ISPConfig source (`quota_lib.inc.php`, `remote.d/sites.inc.php`). Not yet run on a live server: check the units
  on a test server.
- `server_get_app_version` answers `{"ispc_app_version": "<version>"}` for server 0 and needs the permission `server_get`.
- `client_templates_get_all` carries the limit fields `limit_web_quota`, `limit_traffic_quota` (megabytes),
  `limit_mailbox`, `limit_database` and `limit_web_domain`, with -1 for unlimited.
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
setting off, a panel must serve a certificate that the host trusts, for example one from a public authority. Plain HTTP works when the server's SSL
setting is off, but it sends the remote user's password in clear text and is for tests only.

## The remote user's password

The remote user's password is read from the server's **Password** member (SDK 3.9.0; hosts from 0.12.0 fill it). A server
saved earlier with the password in the **API token** keeps working: the token is used when the password is empty.

## What the plugin does not do

ISPConfig can also manage mail domains and mailboxes, DNS zones, databases, cron jobs, Let's Encrypt on later sites, alias
domains, FTP and shell users. The SDK 3.19.0 provisioning contract has no way for a plugin to offer such extra account
actions to the host, so they are not implemented. The account listing reads one client record per account
(`client_get`), because `client_get_all` answers only numbers and the remote API has no bulk read; the domain is not read
there and is reported as unknown.

## Dependencies

The plugin references `Microsoft.Extensions.Configuration` only because the SDK's `ProvisioningProviderBase` takes an
`IConfiguration` in its constructor and the host hands every plugin the configuration of its own section. This is the
documented plugin contract, and the plugin never reads a setting from it (the manifest declares none): the server and its
credentials arrive in each call. It is therefore not a use of configuration below the root in the sense of the workspace
rule, and the package leaves with the base class once the contract no longer needs it.

## Brand assets

The ISPConfig name and logo belong to their owner and are used here only to identify the integration, unaltered. The plugin icon and the mark on the cover are the ISPConfig logo mark, the red and grey monitor published by the project at https://www.ispconfig.org/ (`/assets/img/logo-mark-48.png`, and the same mark in `/assets/img/apple-touch-icon.png`); the icon is the 512 by 512 version of it, checked against that download for shape and exact colours. No logo here is drawn or redrawn.
