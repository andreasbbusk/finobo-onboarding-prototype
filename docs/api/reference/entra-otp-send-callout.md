# The Entra one-time-code callout

When a customer signs up or resets a password, Entra External ID builds a one-time code and, with a custom email provider configured, posts it to the Entra mail router's `POST /otp-send` instead of mailing it. This page records what Entra actually sends. It was captured on dev on 2026-10-09, with our API driving Entra's native authentication API, so nobody has to wire the tenant again to find out. Microsoft's own [payload reference](https://learn.microsoft.com/en-us/entra/identity-platform/custom-extension-email-otp-send-data) is the documented schema.

## The sign-up payload

The address, the code and the client IP are masked. Everything else is as received.

```json
{
  "type": "microsoft.graph.authenticationEvent.emailOtpSend",
  "source": "/tenants/79ec13bb-1404-4534-974b-c2770957ec00/applications/07f4d424-3dd5-48ca-ba7b-61ef2764fa3a",
  "data": {
    "@odata.type": "microsoft.graph.onOtpSendCalloutData",
    "otpContext": {
      "identifier": "[masked]",
      "oneTimeCode": "[masked]"
    },
    "tenantId": "79ec13bb-1404-4534-974b-c2770957ec00",
    "authenticationEventListenerId": "fd69082f-9be1-4d14-85f5-f0220e19c4ef",
    "customAuthenticationExtensionId": "1568dfef-66ef-4ac3-9346-3c6b515d6c16",
    "authenticationContext": {
      "correlationId": "45dda890-8972-4437-bf0f-de2e5c7659d0",
      "client": {
        "ip": "[masked]",
        "locale": "en-us",
        "market": "en-us"
      },
      "protocol": "UNDEFINED",
      "requestType": "signIn",
      "clientServicePrincipal": {
        "id": "67bd5008-0b2f-4340-8d76-b5e96266b952",
        "appId": "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a",
        "appDisplayName": "finobo-web-customers",
        "displayName": "finobo-web-customers"
      },
      "resourceServicePrincipal": {
        "id": "67bd5008-0b2f-4340-8d76-b5e96266b952",
        "appId": "07f4d424-3dd5-48ca-ba7b-61ef2764fa3a",
        "appDisplayName": "finobo-web-customers",
        "displayName": "finobo-web-customers"
      }
    }
  }
}
```

## The other flows

The password reset and a new code requested during sign-up carry the same fields and the same values. Only `correlationId` differs.

| Flow | `correlationId` |
| --- | --- |
| Sign-up | the sign-up's own |
| New code during sign-up | the same as the sign-up's first code |
| Password reset | its own |

No field beyond Microsoft's schema is sent: no user object, no name. Nothing in the payload tells a sign-up from a reset.

## The fields that matter

| Field | Value seen | What the router does |
| --- | --- | --- |
| `data.tenantId` | our tenant | Refuses the call with 403 when it is not the configured tenant |
| `data.otpContext.identifier` | the address | Must be present, else 400; the mail's recipient; never logged |
| `data.otpContext.oneTimeCode` | the code | Must be present, else 400; mailed; never logged |
| `authenticationContext.requestType` | `signIn`, for sign-up and reset alike | Logged only |
| `authenticationContext.client.locale` | `en-us` | Logged only |
| `authenticationContext.client.market` | `en-us` | Logged only |
| `authenticationContext.correlationId` | one per flow | Must be present, else 400; logged, and part of the mail's idempotency key |
| `authenticationEventListenerId` | the listener | Logged only |
| `customAuthenticationExtensionId` | the extension | Logged only |
| `clientServicePrincipal.appId` | `finobo-web-customers` | Logged only |
| `authenticationContext.client.ip` | the caller's IP | Not read |
| `protocol` | `UNDEFINED` (Microsoft's example says `OAUTH2.0`) | Not read |

The router mails the code through Resend and answers 200 with Entra's continue body. It answers 503 without calling Resend when the address already has five codes delivered or in flight in the last 15 minutes, and 502 when the mail was not sent. A failed send gives its place in the cap back.

## What this means

- `requestType` cannot choose the mail template. It is `signIn` for sign-up and for reset.
- `locale` cannot choose the language. The call is server to server, so `en-us` says nothing about the customer.
- A new code shares its flow's `correlationId`, so an idempotency key must include the code.
- The custom extension must be assigned to `finobo-web-customers`, the application the API signs in through, not to the router's own registration.

## Not captured

A new code during password reset. The web's code step crashes before it can ask for one (PLAT-474).

## How it was captured

A temporary commit on PR #388 logged the whole body with the address, the code and the IP masked (`213aaa77`). The three flows were run on dev, and `f855f209` reverted it right after.
