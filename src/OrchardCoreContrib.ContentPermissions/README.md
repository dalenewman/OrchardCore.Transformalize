# Content Permissions

This solution builds Content Permissions from source against Orchard Core 3.0.1. The module keeps the `OrchardCoreContrib.ContentPermissions` feature ID and the `ContentPermissionsPart` settings and data format used by the original package.

The source comes from FieldmanPortal commit `c814b5a9816c53d7933e8fa35cd46e7632dbfc0c`. That copy was based on [OrchardCoreContrib.Modules](https://github.com/OrchardCoreContrib/OrchardCoreContrib.Modules) commit `d6515d6` and the access-denied redirect helper from tag `OCC.ContentPermissions.1.1.0`. The source and binaries are distributed under the included BSD 3-Clause license.

On a new Orchard site, enable **Content Permissions** under **Configuration → Features**. Attach the **Content Permissions** part to a content type and enable role or user restrictions in the part settings. Set the allowed roles or users in the item's **Permissions** tab.
