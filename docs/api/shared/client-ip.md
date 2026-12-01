# Trusted-proxy client IP

Legitimate traffic reaches this API server-to-server from `apps/web`, so the connection IP
alone would put every end user into the web tier's egress address, one rate-limit bucket for
the whole product. `ClientIpResolver` produces the one address a request is attributed to,
and the rate limiter partitions on it.

```mermaid
flowchart TD
    Browser["Browser"] --> Web["apps/web adds x-finobo-client-ip<br/>plus x-finobo-proxy-secret"]
    Web --> Ingress["Container Apps ingress<br/>appends X-Forwarded-For"]
    Direct["Direct caller, no secret"] --> Ingress
    Ingress --> Fwd["UseForwardedHeaders: rewrites the connection IP<br/>only from TrustedProxy:KnownNetworks"]
    Fwd --> Resolve["ClientIpResolver.Resolve"]
    Resolve --> Configured{"TrustedProxy:Secret configured?"}
    Configured -- no --> Conn["Connection IP wins"]
    Configured -- yes --> Present{"Both headers present exactly once?"}
    Present -- no --> Conn
    Present -- yes --> Matches{"Secret matches, compared in constant time?"}
    Matches -- no --> Conn
    Matches -- yes --> Parses{"Forwarded value parses as one IP address?"}
    Parses -- no --> Conn
    Parses -- yes --> Forwarded["Forwarded client IP wins, normalised"]
```

Two independent mechanisms sit in that path. `UseForwardedHeaders` decides whether
`X-Forwarded-For` may rewrite `Connection.RemoteIpAddress` at all, and accepts it only from the
CIDR ranges in `TrustedProxy:KnownNetworks`. The resolver then decides whether to prefer the
forwarded `x-finobo-client-ip` over that connection address, and only the shared secret in
`TrustedProxy:Secret` settles it. Web holds the same value as `TRUSTED_PROXY_SECRET`. Every
negative branch ends in the same place: the connection IP, with no error and no log line. The same
secret decides whether a request may continue the web's trace ([traces](telemetry/sentry/traces.md)).

**Every environment trusts loopback and nothing else.** `bicep/api.bicep` sets
`TrustedProxy__KnownNetworks__0` to `127.0.0.1/32` for the API in dev, staging, prod and every
preview, and leaves `ForwardLimit` at 1. A direct call to a preview's API showed
`::ffff:127.0.0.1` as the connection address: the ingress reaches the container over IPv4
loopback, which Kestrel's dual-mode socket reports IPv4-mapped. The middleware maps such an
address back to IPv4 before it matches `KnownNetworks`. So a direct caller, Bruno for one, is
keyed on the address the ingress appended as the rightmost `X-Forwarded-For` entry, and an entry
the caller wrote to the left of it is never read. The web calls the API by app name. What was
measured on dev is only that the ingress log's `XForwardedFor` column is empty for those calls
([`bicep/README.md`](../../../bicep/README.md)). Neither the header the API receives nor the
connection address was measured. Inferred: the API finds no entry to rewrite, so the connection
address stays loopback. Either way the signed header decides whenever its secret matches, as
before.

## The files

| File | Job |
| ---- | --- |
| `Api/Http/TrustedProxy/ClientIpResolver.cs` | resolves the attributed address; the fallback lives here |
| `Api/Http/PlatformHeaders.cs` | the two header names, kept in step with `packages/api-contracts` |
| `Api/Http/TrustedProxy/TrustedProxyOptions.cs` | `Secret`, `KnownNetworks`, `ForwardLimit`, bound from `TrustedProxy` |
| `Api/Http/TrustedProxy/PlatformTrustedProxyStartup.cs` | derives `ForwardedHeadersOptions` and mounts the middleware, first in `PlatformPipeline` |
| `bicep/api.bicep` | trusts the ingress's loopback hop, in every environment |
| `Core/Security/SecretComparer.cs` | constant-time secret comparison |
| `ContractTests/Http/ClientIpResolutionTests.cs` | which address wins, per branch, paired positive and negative |
| `ContractTests/Http/ForwardedHeadersSpoofingTests.cs` | that `X-Forwarded-For` is honoured only from a known network, and only its rightmost entry |

## Worth knowing

- **An empty `KnownNetworks` must not mean "trust nobody", and does not.**
  `ForwardedHeadersMiddleware` skips its origin check when both `KnownProxies` and
  `KnownIPNetworks` are empty, and then honours the header from any caller. So the
  unconfigured case sets `ForwardedHeaders.None`, which closes the hole a client could use to
  spoof its own address past the rate limiter. The framework's default loopback proxy is
  cleared for the same reason, so loopback is trusted only where `api.bicep` names it.
- **The forwarded value must parse as one address.** A list, an IPv4 `ip:port` or `unknown`
  falls back to the connection IP. A bracketed IPv6 with a port, `[2001:db8::1]:443`, parses as
  `2001:db8::1`, and a zone such as `fe80::1%25` is kept. The key is the normalised form, so
  `2001:DB8:0:0::1` and `2001:db8::1` share one partition, and so do `::ffff:203.0.113.9` and
  `203.0.113.9`. `IPAddress.TryParse` also takes the classful shorthands
  `123` (`0.0.0.123`) and `1.2.3` (`1.2.0.3`). That is harmless once the web forwards the
  ingress's entry, and `ClientIpResolutionTests` pins it.
- **If the ingress stops connecting over loopback, direct callers fall back to the connection
  address.** The rule then matches nothing, which is the safe direction. Why the hop is loopback
  is inferred, not documented: peer-to-peer encryption is on, and Microsoft says the receiver
  decrypts the ingress's traffic, which fits a proxy inside the replica.
- **Another app in the environment might choose its own address.** Whether an `X-Forwarded-For`
  sent on a by-name call reaches the API unchanged is not measured. Every app in the environment
  is ours, and the web sends none.
- **The web forwards the last `X-Forwarded-For` entry of its own request.** The web's ingress
  appends the address it saw there, and keeps any entry the browser sent to the left of it.
  `X-Real-IP` is not set by the ingress, so it is the browser's to choose and the web ignores it.
- **A secret mismatch falls back silently, by design.** Rotating the secret needs a
  coordinated web and API deploy, and during the skew the two halves disagree. A resolver that
  threw would turn a routine rotation into an outage; degraded bucketing is the intended
  failure mode.
- **A repeated header falls back too.** A duplicated `x-finobo-client-ip` is the shape a
  header-injection attempt takes, and there is no defensible way to pick one of two values.
- **`ForwardLimit` is 1 because exactly one proxy sits in front of this API.** It is how many
  entries are consumed from the right of `X-Forwarded-For`. The middleware also stops at the
  first entry whose sender is outside `KnownNetworks`, and a caller's own address is never
  loopback, so with today's rule the limit is the second guard rather than the first. Raising it
  only makes sense after adding another proxy in front of this one; it is not a setting to tune.
- **The header names are declared twice, and a test keeps them equal.** They live in
  `packages/api-contracts/shared/headers.ts` for the web tier and in `PlatformHeaders`
  here. `openapi.json` does not carry them, so nothing generates them, and
  `CrossLanguageContractTests.Matches_the_header_name_the_web_tier_sends` is the whole
  mechanism.
- **An unparseable `KnownNetworks` entry fails host start**, naming the value, because a
  range dropped silently would leave the list empty and turn the feature off. Host
  construction runs during `dotnet build`, so a bad range fails the build too
  ([host construction](../reference/cross-cutting.md#host-construction-runs-during-dotnet-build)).
