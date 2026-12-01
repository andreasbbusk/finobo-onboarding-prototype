using '../platform.bicep'

import { humanAccessGroupObjectId as groupObjectId } from '../modules/human-access.bicep'

// containerRegistryName is deliberately absent, and so is the copy that used to be in each of the
// three environment parameter files. The name is derived by modules/naming.bicep and defaulted from
// there on both layers, so there is one place it is written. Set it here only to work around a
// global name collision — and then set it in the three environment files too, or main.bicep will
// build a login server for a registry that does not exist.

// Imported so this and the environment parameter files cannot drift (D93).
param humanAccessGroupObjectId = groupObjectId
