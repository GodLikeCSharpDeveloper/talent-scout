# Error logging

`FailureLogging` defines the shared policy used by the HTTP exception handler, background workers, provider callbacks and realtime publishing.

- Expected validation, access and business rejections: Information, with a reason and no exception stack.
- Provider failures: Warning. Original causes are preserved when a low-level exception is mapped to an API response.
- Unexpected failures, including programming errors wrapped by a delivery operation: Error, with the original exception chain and stack.
- Cancellation requested by the caller: no failure log.

Log at the boundary that handles the failure. A service that rethrows preserves the exception instead of logging the same failure again. Recovery failures are separate operations and are logged independently.

Entries include the operation, resource identifier where available, and the current trace identifier. HTTP responses include a trace identifier but never expose internal exception stacks. Logs do not intentionally include request bodies, authorization codes, session tokens, provider tokens or secrets. Outgoing HttpClient diagnostics default to Warning to avoid routine URL and request noise. Do not enable sensitive-data logging for EF Core or IdentityModel.

Known LinkedIn identity validation failures are returned as results. Their safe reasons are logged and passed back to the extension; raw identity tokens and claim values are not included. Unexpected sign-in failures are logged at Error and return a generic message.
