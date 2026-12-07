# Rotate the vault master key

The master key seals the vault's secrets (platform credentials, the SMS key, the gateway's signing keys) and every
sealed column (linked shoppers' profiles, audit payloads, order snapshots, webhook payloads, connector test results).
Rotate it when it may have been exposed, when someone who could read it leaves, or on your own schedule.

Every sealed value names the key that sealed it. A rotation has three steps: bring in the new key with the old one
listed as *previous*, re-seal, then remove the old key. Between the steps everything keeps working.

Allow ten minutes. There are two restarts of a few seconds each.

## Before you start

- Take a backup (`./backup.sh`) and keep the **old** key with it: that backup can only be read with the old key.
- Pick a quiet time. Shoppers who are in the middle of linking their account must start again, and the per-phone SMS
  send counts start from zero.

## 1. Bring in the new key

On the server, in `deploy/vps`:

```bash
sudo install -o 1654 -g 1654 -m 0400 secrets/vault-master-key secrets/vault-master-key-previous
openssl rand -base64 32 | tr -d '\r\n' | sudo tee secrets/vault-master-key > /dev/null
docker compose up -d --force-recreate api worker
```

Back up the new `secrets/vault-master-key` now, away from the database backups.

## 2. Re-seal

Sign in to the console as an Admin and call the re-seal with your access token (there is no console page for it):

```bash
curl -X POST https://$ADMIN_DOMAIN/admin/master-key/reseal -H "Authorization: Bearer $TOKEN"
```

Do this straight after step 1: until it has run, the phone hashes stored with existing links were made with the old key and match nothing.

The answer reports `resealed`, `unreadable` and `rehashedPhones`, and the state after it. You are done with this step
when `status.stale` is `0`. `GET /admin/master-key` shows the same state at any time: for each place sealed values
are kept, how many each key id seals.

- It is safe to run again, and to run again after an interruption.
- `unreadable` above zero means some values were sealed by a key the server does not hold (neither current nor
  previous). They are left as they are. Do **not** go on to step 3 until you know why.

## 3. Remove the old key

Wait 48 hours first if you can. Responses kept for `Idempotency-Key` retries are sealed too and live in Redis for that
long; they are not re-sealed. Once the old key is gone, an agent retrying a request from before the rotation with the
same key is answered 503 until the entry expires, instead of getting its stored answer. Nothing is run twice.

```bash
: | sudo tee secrets/vault-master-key-previous > /dev/null
docker compose up -d --force-recreate api worker
```

Check `GET /admin/master-key` once more: `previousKeyIds` is empty and `stale` is `0`.

## If something goes wrong

- **The api does not start after step 1.** The key file is not the base64 of 32 bytes, or is not readable by the
  container user (owner 1654, mode 0400). Fix the file and recreate.
- **You want to go back before step 3.** Swap the two files and recreate: the old key becomes current again and the
  new one previous. Run the re-seal again to move everything back.
- **You removed the old key too early.** Put it back in `secrets/vault-master-key-previous`, recreate, re-seal.
- **Restoring an older backup.** A dump taken before the rotation needs the old key: put it in
  `secrets/vault-master-key-previous`, restore, re-seal.

## Other deployments

Anywhere else, the same two settings apply: `KeyVault__MasterKey` (current) and `KeyVault__PreviousMasterKeys__0`,
`__1`, … (previous). Empty entries are ignored.
