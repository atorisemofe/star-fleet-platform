# Project brief

Star Fleet is a multi-tenant SaaS for managing Star Micronics printers through Star's existing cloud services. It uses one platform-controlled master SMCS account for customer devices. This shared-account model and the cross-service identity behavior below are product-owner confirmations, not independent live tests or documentary proof of terms.

Customers manage their own organizations, members, locations and assigned devices. The application database determines tenant ownership; account-wide Star inventory never grants a customer access. Star Printer Manager and Easy Deployment remain separate service clients inside one Star integration module. Easy Deployment registration is expected to make the same device ID visible in Printer Manager when both use the same SMCS account email.

The product is Star-only for the foreseeable future. It excludes print-job delivery, CloudPRNT hosting, receipt contents, POS and payment features, other printer manufacturers, arbitrary command execution and unrestricted SCF proxying.

Initial business modules are identity/access, organizations, locations, Star integration, registration, monitoring, configuration, firmware, audit, notifications, billing, reseller management, reporting and external APIs. Implement each as a modular monolith only when the roadmap reaches it.

The initial slice provides organization creation/listing and location creation/listing with role checks, tenant-scoped SQL context, row-level security and transactional audit events. Authentication, invitations, device workflows and provider integration remain incomplete.
