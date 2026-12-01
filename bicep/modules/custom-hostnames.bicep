// The custom hostname each app serves, per environment. A blank one serves the generated host only.
// Each needs its DNS records before the release that first carries it: bicep/README.md#custom-hostnames.

type HostnameByEnvironment = {
  dev: string
  staging: string
  prod: string
}

type HostnameByApp = {
  web: HostnameByEnvironment
  api: HostnameByEnvironment
  entraMailRouter: HostnameByEnvironment
}

@export()
var customHostnames HostnameByApp = {
  web: {
    dev: ''
    staging: 'app.beta.finobo.dk'
    prod: 'app.finobo.dk'
  }
  api: {
    dev: ''
    staging: 'api.beta.finobo.dk'
    prod: 'api.finobo.dk'
  }
  // A custom one keeps the App ID URI under 120 characters and survives a recreated environment,
  // whose generated host changes while Entra still stores the old one.
  entraMailRouter: {
    dev: ''
    staging: 'mail-router.beta.finobo.dk'
    prod: 'mail-router.finobo.dk'
  }
}
