# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.3.0] - 2026-12-03

### Added

- Usage: the plugin reads the disk and traffic of an account from `quota_get_by_user` and `trafficquota_get_by_user`, summed over its sites and reported in bytes with the sites' limits (it answered `NotSupported` before).
- Package listing: the plugin implements `IProvisioningPanelPackagesPlugin` and lists the main client templates with their disk, traffic, mailbox, database and web site limits. The manifest lists `provisioningPanelPackages`.
- The connection test reports the panel version from `server_get_app_version`.
- Product options of a create set the site quotas, address, PHP and Let's Encrypt, the client's language and theme, the web server and the reseller (see the README). Without options the values sent are the ones sent before, plus `ssl_letsencrypt` set to `n`.

### Changed

- Built on Hostpanel.Sdk 3.19.0; `minHostVersion` is now 0.12.0 and `plugin.json` names the SDK in `sdkPackageVersion`.
- The remote user's password is read from `PanelServerConnection.Password`, with the API token as the fallback for a server saved earlier.
- The README no longer lists host gaps that are closed, names the features the SDK cannot carry, and records the units of the usage figures.

## [1.2.0]

### Changed

- The plugin is built on Hostpanel.Sdk 3.11.0.
- The address of a server (the scheme from the saved HTTPS setting, the host, the port, and the brackets around an IPv6
  literal) is built by the SDK's `PanelServerAddress` and no longer by a copy in the endpoint, so the plugin and the host
  spell it the same way. The default port stays 8080. A host name that carries a path, a query, credentials, a percent sign
  or white space is refused before any request, as before for the first three and now for the rest. The unused port range
  constants are removed, and a test pins the brackets of an IPv6 literal.
- `minHostVersion` is now 0.9.0, the first host release that ships Hostpanel.Sdk 3.11.0 (host 0.8.0 ships 3.10.0, and a host refuses a plugin built on a newer SDK than its own). The plugin calls `PanelServerAddress`, which is new in 3.11.0, and an older host does not have it, so the call would fail there with a missing type error.

## [1.1.0]

### Added

- Login details: the plugin implements `IProvisioningPanelLoginPlugin` and lists the `provisioningPanelLogin` capability. The
  client sees the user name, the first site of the account, the server's address and the address of the panel's login page,
  and no password, because ISPConfig never reveals one.
- The manifest has an empty `settings` member, so the three panel plugins declare their settings the same way.

### Changed

- `minHostVersion` is 0.7.0 (it was 0.4.0). The plugin declares the `provisioningPanelLogin` capability (SDK 3.9.0), and
  0.7.0 is the first host release that reads it. An older host would refuse the manifest.
- Built on `Hostpanel.Sdk` 3.10.0.
- The README no longer lists the host gaps of the first release. It says where the remote user's password is read from and
  why that stays the API token field until a host release fills `PanelServerConnection.Password`, names the supported
  ISPConfig line (3.2), explains why usage still answers `NotSupported`, and says why the configuration package is
  referenced.

## [1.0.1] - 2026-11-12

### Fixed

- Faults are now read the way the ISPConfig JSON server sends them. The server gives every fault the code `remote_fault`
  and drops the fault's own code, so the plugin placed none of them and every call that met one threw, among them the
  lookup of a user name that no login holds, which a create of a new account starts with. A fault is now placed by its
  fixed text in the ISPConfig source: the sentences of a refused function and of a refused sign in, the sentence of a
  user name that no login holds, and a validation report of exactly the shape the panel builds, each believed only
  from the functions that raise it. Any other text still throws.
- A repeated create is settled against the ISPConfig source. `client_add` for a user name that a login already holds is
  rejected with the validation report and writes nothing, also when the login belongs to no client, such as the panel's
  own administrator. The create is answered from the client a second lookup finds, or refused with `Other` when there
  is none. Tests cover a user name taken by a client and by a login without one.
- The README no longer says that the JSON server hands arguments to the function by position, because it reads them by
  name, and it now lists `client_get_id`, the permission the panel checks for `client_get_groupid`.
- A client is now read in two calls. `client_get_by_username` answers the `sys_user` row of the login, so the plugin takes only the client number from it and reads the client record with `client_get`. Before, the lock state, the main template and the web server of every client were read from a row that does not hold them.
- A timeout the caller did not ask for is a `TimedOut` failure instead of a cancellation, and the body deadline and the sign out limit run on an injected clock.
- An answer that does not come from the configured scheme, host and port is refused before its body is read (`UnexpectedHost`).
- Only `HttpRequestException` and `IOException` are reported as a transport failure, and no failure carries an inner exception.
- The README states the self signed certificate limit of the SDK transport and which fault codes throw.

### Changed

- The `.editorconfig` holds only rules that apply to this repository. The StyleCop rules (no analyzer package is
  referenced), the suppressions of rules the build never enables, the claim that `dotnet format` runs in CI and the
  preference for primary constructors, which contradicted `rules/code-style.md`, are gone.
- The plugin is built on `Hostpanel.Sdk` 3.7.0, because it calls the new
  `IPanelTransport.CreateClient(PanelServerConnection)`.
- The client of a session is created for its server, so the operator's setting "accept a self signed certificate" now
  works for ISPConfig, which installs with a self signed certificate. The README section on self signed certificates
  describes the setting instead of the old limit.
- The sender uses `PluginHttp` of the SDK for the send, the bounded and timed read of the body and the check of the final
  host. The hand written body reader, host check, connection fault wrapping and deadline are gone, and a refused or
  dropped connection arrives as `PluginHttpFault.Transport` and is mapped to `IspConfigFailure` in one place. The wait
  for the headers now has a limit of its own (`IspConfigRpc.HeadersTimeout`, 60 seconds) instead of relying on the
  host's timeout alone.
- The password of a new client prints as `SecretMask.Text` of the SDK, and the private mask constant is gone.
- Tests run the SDK checks `PluginHttpContract.AssertRedirectIsNotFollowedAsync` and the two
  `PanelTransportContract` self signed checks against a transport double, and cover that the session asks for the client
  of its server.

## [1.0.0] - 2026-11-12

### Added

- First release: the ISPConfig panel plugin for Hostpanel, built on `Hostpanel.Sdk` 3.5.0. It creates, suspends, unsuspends and terminates accounts, changes the package and the password, tests the connection and lists accounts for reconciliation. Single sign on and usage are answered as not supported.
- The icon is the official ISPConfig mark as the ISPConfig website serves it, a PNG, unaltered. The cover and the screenshots show it.
