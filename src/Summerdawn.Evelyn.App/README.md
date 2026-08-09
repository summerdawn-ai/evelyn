# Summerdawn.Evelyn.App

## Overview

Shared app/client core for Evelyn user-facing applications. This project keeps UI-independent app behavior in one place so mobile and future web clients can reuse the same endpoint contract, connection workflow, persisted chat state, and message orchestration.

## Structure

- `Models/` — connection settings, chat message, query request/response, and persisted session shapes
- `Services/` — connection validation, API access, session persistence, and the shared view-model that powers both the dedicated connection flow and the chat screen
- `Storage/` — abstractions for preferences and secure secret storage

## Usage

Reference this project from a client shell such as `Summerdawn.Evelyn.App.Maui` and provide platform-specific implementations of `IAppPreferences` and `ISecretStore`. The shell can present connection setup and chat as separate screens while still reusing one persisted session model.

## Dependencies

- .NET 10
- `HttpClient` from the hosting shell for API calls

## Development

- Keep this project free of MAUI, Blazor, or platform-specific UI types so it stays reusable across app surfaces.
- Extend the shared models/services here first when a feature belongs to multiple client shells.
