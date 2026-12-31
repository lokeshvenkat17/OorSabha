# Transfer the PlatformAdmin assignment

Use this backend CLI only to replace the person holding the existing PlatformAdmin slot. It works on a confirmed, pending or revoked assignment. It never creates a slot. Revocation does **not** reopen bootstrap. For the same person's lost credentials, use the separately controlled recovery procedure in [Staff access](../../services/api/STAFF-ACCESS.md). There is no HTTP succession operation.

## Release gate: independent custody

**Leave succession disabled (no pin file) until a release custodian has verified and recorded all of the following.** This repository provides no operational keys, default approvers or authorization to run a transfer.

- Use a trusted Linux CLI host. Pin the released binary, its runtime, working directory, database connection and existing staff seed-wrapping key via a restricted launcher. A signer or CLI operator must not be able to change that launcher, the binaries, the pin file or its ancestors, or issue arbitrary SQL with the service account. A signature check in a CLI cannot constrain a database owner or a host administrator. If these privileges cannot be separated, do not enable succession.
- Enroll one named operator and one different named approver. Verify each identity and key fingerprint independently. Each controls a distinct RSA signing key (3072–8192 bits) on a separate protected signer; never use the staff seed-wrapping key. Private signing keys do not belong on the CLI/API host, in its environment, or in the repository. Distinct keys alone cannot establish distinct human custody. The approver must also be independent of both outgoing and incoming staff; names must identify individuals, not aliases or shared accounts.
- The custodian installs `/etc/oorsabha/platform-succession.pins` as a **root-owned regular file, mode 0444**, under root-controlled real directories without group/other write access. Verify ownership, ACLs and mount controls during provisioning. No symlinks, path argument, environment override, online key lookup or caller-supplied verification key. The pin file contains five lines in this order: deployment identifier, named operator identifier, named approver identifier, operator public key, approver public key. Each key is one line of Base64 DER SubjectPublicKeyInfo, not PEM. Use unique deployment IDs and keys per environment. Identifiers start with an ASCII alphanumeric, are 1–64 characters, and thereafter may also contain `.`, `_`, `-`.
- Retain the singleton's original `staff.bootstrap` audit receipt, and protect the receipts from modification. The command fails closed if the original receipt is absent or ambiguous. Do not recreate missing history. Never mount live pins/keys on clones. After restore, rollback or fork, old receipts and row versions may reappear: disable succession before opening access and provision a fresh deployment identity and keys before reenabling it. On loss, compromise, rotation or handover of a signing key, quiesce CLI executions, disable the old pins, reverify the signers, and install new pins through independent change control. Never accept an ad hoc replacement key with a request.

## Request and authorize

Use a private encrypted volume, `umask 077`, and a new 0700 operator directory. Files use absolute canonical paths without symlinked or group/world-writable ancestors. Request and signature inputs must be regular, private 0400/0600 files (at most 16 KiB). Outputs are create-new 0600 files. Do not use temp directories shared with other users, shell tracing, shared documents or CI artifacts. Examples below show arguments **after** the service executable; adapt only through the authorized launcher.

```text
staff succession-request OUTGOING INCOMING REASON_TICKET /private/operator/request
```

The CLI briefly locks slot 1 and writes a manifest, without changing the assignment or issuing credentials. It emits no success output. Privately deliver the same unmodified file to both signers. Each signer must inspect its contents on their own trusted device, verify the deployment and the old and new individuals against the ticket, and explicitly agree to ending current access. Do not sign an opaque digest or a blank template.

The generated manifest is printable ASCII, separated by single spaces, with **no trailing newline**:

```text
OorSabha.PlatformAdmin.succeed.v1 DEPLOYMENT OPERATOR APPROVER BOOTSTRAP_RECEIPT ROW_VERSION OLD_STATE OUTGOING INCOMING TICKET NONCE ISSUED_AT
```

`OLD_STATE` is `confirmed`, `pending` or `revoked`. The bootstrap receipt identifies the database lineage. The version includes the PostgreSQL transaction epoch and the locked row's `xmin`. `ISSUED_AT` is UTC Unix seconds. Authorization lasts ten minutes. Login, logout, confirmation, recovery, revocation or another committed row update can invalidate the request earlier. If it becomes stale, obtain two new signatures over a fresh request. The two signatures cover the exact same manifest bytes using RSA PKCS#1 v1.5 with SHA-256. Store each detached signature as Base64 in its own private file. For an independently held OpenSSL-compatible signing key, the equivalent operation on **each signer's device**, in a fresh private directory, is:

```sh
# The variables are paths only. Do not pass a passphrase in an argument or environment variable.
( set -e; set -C; umask 077
  openssl dgst -sha256 -sign "$SIGNER_KEY" -out "$PRIVATE_DIR/signature.der" "$REQUEST"
  openssl base64 -A -in "$PRIVATE_DIR/signature.der" > "$PRIVATE_DIR/signature.b64" )
```

Only the detached signature goes back to the controlled executor. Treat the manifest plus both signatures as a short-lived authorization: anyone with the files **and** access to the privileged launcher could present them. The named operator is responsible for the private credential handoff; a signature does not verify the person receiving a file.

## Execute, confirm and handle failures

```text
staff succeed /private/operator/request /private/operator/operator.sig /private/operator/approver.sig /private/operator/new-bundle
staff confirm INCOMING OPERATOR REASON_TICKET /private/operator/fresh-six-digit-code
```

On successful transfer, the existing row now names the successor. The old password, TOTP seed and session no longer authorize access. The successor cannot log in until confirmation within 15 minutes, and must use a later TOTP step for login. Privately deliver the new bundle to the verified successor and follow the password, TOTP and secure disposal instructions in [Staff access](../../services/api/STAFF-ACCESS.md). Do not rotate the shared seed-wrapping key as part of succession. Success does not grant or change any VillageAdmin, resident or organization access.

The transfer locks the row, checks its current version and the unspent nonce, replaces both factors, clears the session and appends two audit records in **one database transaction**. `staff.succession-approved` identifies the pinned approver and outgoing holder; `staff.succeed` identifies the pinned operator and incoming holder. Both carry PlatformAdmin scope, the signed reason ticket, UTC timestamp and the signed nonce as correlation ID. An exact retry is refused, not treated as a second success. Keep protected host execution logs for attribution of the launcher invocation; the audit identities attest to the two signatures.

Exit `0` means request file created or transfer committed, `1` refusal/error, `2` invalid invocation. Never infer commit from the presence of a bundle. Filesystem creation cannot roll back with PostgreSQL: after a write failure, interruption or ambiguous exit, quarantine the private output, inspect the current slot and both audit receipts through authorized read access, and do not deliver or reuse an unverified bundle. For a new attempt use a fresh output filename, request and approvals. If the transfer committed but its bundle was lost, use controlled recovery of the **current named holder**. Never delete the singleton, bootstrap over it, edit the audit, or change the clock to make an expired approval valid.
