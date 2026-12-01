/** The deployed app's hosts and the environment each reports. Any other host is local or a preview. */
export const APP_HOST_ENVIRONMENTS: Readonly<Record<string, 'production' | 'staging'>> = {
  'app.finobo.dk': 'production',
  'app.beta.finobo.dk': 'staging',
}
