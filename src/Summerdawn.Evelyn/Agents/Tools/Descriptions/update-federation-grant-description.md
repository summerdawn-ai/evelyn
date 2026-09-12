Update an inbound sharing grant's caller name and policy.

- `id` identifies the grant to update.
- `name` is the caller's friendly name.
- `policyText` is the replacement policy in the exact form `Access to <scope>.`, preserving the requested resource and all meaningful restrictions.

Preserve the requested resource and all meaningful restrictions in the concise standardized policy. Do not broaden the requested scope.

After the tool completes, include the full policy text in your response for the benefit of the user.