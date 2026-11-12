# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Fixed

- A client is now read in two calls. `client_get_by_username` answers the `sys_user` row of the login, so the plugin takes only the client number from it and reads the client record with `client_get`. Before, the lock state, the main template and the web server of every client were read from a row that does not hold them.
- A timeout the caller did not ask for is a `TimedOut` failure instead of a cancellation, and the body deadline and the sign out limit run on an injected clock.
- An answer that does not come from the configured scheme, host and port is refused before its body is read (`UnexpectedHost`).
- Only `HttpRequestException` and `IOException` are reported as a transport failure, and no failure carries an inner exception.
- The README states the self signed certificate limit of the SDK transport and which fault codes throw.

## [1.0.0] - 2026-11-12

### Added

- First release: the ISPConfig panel plugin for Hostpanel, built on `Hostpanel.Sdk` 3.5.0. It creates, suspends, unsuspends and terminates accounts, changes the package and the password, tests the connection and lists accounts for reconciliation. Single sign on and usage are answered as not supported.
- The icon is the official ISPConfig mark as the ISPConfig website serves it, a PNG, unaltered. The cover and the screenshots show it.
