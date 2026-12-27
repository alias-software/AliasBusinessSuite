# ALIAS CRM demo on your computer

For anyone who wants to see the CRM. No programming needed. All data is invented; do not enter real customer data.

The demo runs only on your computer: no other computer on the network can open it. It never starts by itself. Stop it after use.

## 1. What you need
- **Docker Desktop**, installed and running (the whale icon near the clock). On Linux: **Docker Engine 28 or later**, with Compose. Older versions let other computers on the same network reach the demo.
- **Access to the repository on GitHub**: a GitHub account that the project owner has added. Git may ask you to sign in.
- **Git**, and an internet connection for the first start.
- About 5 GB of free disk space.

## 2. Get the files
Open PowerShell and type:

```powershell
git clone https://github.com/alias-software/AliasBusinessSuite.git
cd AliasBusinessSuite
```

If you already have the folder, open PowerShell in it.

## 3. The commands

| You want to | Windows PowerShell | Git Bash or Linux |
|---|---|---|
| Start | `.\deploy\demo.ps1 start` | `bash deploy/demo.sh start` |
| See the password | `.\deploy\demo.ps1 password` | `bash deploy/demo.sh password` |
| Check whether it runs | `.\deploy\demo.ps1 status` | `bash deploy/demo.sh status` |
| **Stop** (the data is kept) | `.\deploy\demo.ps1 stop` | `bash deploy/demo.sh stop` |
| Start again from zero | `.\deploy\demo.ps1 reset`, then `start` | `bash deploy/demo.sh reset`, then `start` |
| Run the ERP sync (section 5) | `.\deploy\demo.ps1 sync` | `bash deploy/demo.sh sync` |
| See the audit trail (section 5) | `.\deploy\demo.ps1 audit` | `bash deploy/demo.sh audit` |

If Windows says that *running scripts is disabled on this system*, type this first. It applies only to the open window:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
```

The first start takes several minutes. It is finished when you see `The demo is ready: https://localhost:5443`.

## 4. Open the demo
1. Open **https://localhost:5443** in your browser. Type `localhost`; the address `127.0.0.1` does not work.
2. **The browser shows a warning.** This is expected: the demo made its own certificate on your computer, and your browser does not know it. Continue only for this address:
   - Chrome, Edge: *Advanced*, then *Continue to localhost*.
   - Firefox: *Advanced*, then *Accept the Risk and Continue*.
   - Safari: *Show Details*, then *visit this website*.
3. Sign in with one of these users. Type the full e-mail address, with `@demo.alias.example`. They all have the same password, shown by the `password` command.

| E-mail | Atlas Démo SARL | Oasis Démo SA |
|---|---|---|
| `tenant.admin@demo.alias.example` | Administrator | Administrator |
| `sales.manager@demo.alias.example` | Sales manager | no access |
| `sales.rep@demo.alias.example` | Sales representative | no access |
| `read.only@demo.alias.example` | Read only | no access |
| `oasis.rep@demo.alias.example` | no access | Sales representative |
| `multi.company@demo.alias.example` | Sales representative | Sales manager |

## 5. The demo, step by step
The app always opens in French, whatever the language of your browser. After you reload the page it is in French again. The steps use the first part of each e-mail address; type the full address to sign in.

1. **Accounts.** Sign in as `sales.manager`. The list *Comptes clients* shows the accounts of Atlas. Open one, go back, and search for a name.
2. **Create an account.** Choose *Nouveau compte*, type a name, then *Créer le compte*. The new account is in the list.
3. **Read only.** Sign out, then sign in as `read.only`. The *Nouveau compte* button is gone. Open `https://localhost:5443/accounts/new`: the app says that your role does not allow it.
4. **Two companies.** Sign in as `multi.company` and change the company at the top of the page. The list changes completely.
5. **No access to the other company.** As `sales.manager`, open an account and copy its address. Sign out, sign in as `oasis.rep` and open that address: *Compte introuvable*. The app does not reveal that the account exists elsewhere.
6. **Audit trail.** It has no screen yet. In PowerShell, type `.\deploy\demo.ps1 audit` for the last 20 events: who did what, when, and with what result. The times are in UTC. Your account from step 2 is there, as `crm.account.created` by `sales.manager`.
7. **ERP sync.** It has no screen yet either. Type `.\deploy\demo.ps1 sync`. A read-only user tries first and is refused. Then the administrator runs the sync: 12 accounts are created. Run it a second time: 0 are created, so nothing is duplicated. Reload the list to see the new accounts.
8. **Audit trail again.** Type `.\deploy\demo.ps1 audit` once more. The refused attempt is there as `denied`, and the accounts created by the sync are there as `system:connect`. Older events, such as yours, may no longer be among the last 20.
9. **Arabic.** Change the language at the top of the page. The whole layout turns from right to left.

**Then stop the demo.**

## 6. Common problems

| What you see | What to do |
|---|---|
| `Docker is not running` | Start Docker Desktop, wait until it is ready, try again |
| `ports are not available` or `port is already allocated` | Another program uses port 5443. Choose another one: `$env:ALIAS_DEMO_PORT = '5444'` (Bash: `export ALIAS_DEMO_PORT=5444`), then `start` in the same window |
| The start fails while downloading | Check the internet connection and start again; it continues where it stopped |
| The browser cannot open the page | Run `status`. Check that the address starts with `https://` and contains `localhost` |
| The password is refused | Copy it again with the `password` command. After a `reset` there is a new one. After 5 wrong attempts, wait 15 minutes |
| `password authentication failed` in the messages | The data and the passwords no longer match, for example because one Docker volume was deleted by hand. Run `reset`, then `start` |
| The very first start was interrupted, and now the database does not start or a step fails | The database may be half created. Run `reset`, then `start` |
| You pressed Ctrl+C during `start`, or closed the window | Ctrl+C stops the demo by itself. If you closed the window, or are not sure, run `stop` |
| You restarted the computer | The demo does not come back by itself. Run `start`; your data is still there |

## 7. Optional: remove the browser warning
**You do not need this.** It tells Windows to trust the demo's certificate.

**Risk:** a program or person who can read the demo's private key on this computer could then imitate `https://localhost` in your browser. The certificate cannot be used for any other site, and it cannot approve other certificates.

```powershell
.\deploy\demo.ps1 certificate
Import-Certificate -FilePath deploy\.demo\localhost.crt -CertStoreLocation Cert:\CurrentUser\Root
```

Windows asks for confirmation. Close and reopen the browser. **To undo it** (always do this before a `reset`, and when you no longer use the demo):

```powershell
Get-ChildItem Cert:\CurrentUser\Root | Where-Object Subject -eq 'CN=localhost, O=ALIAS CRM demo (local)' | Remove-Item
```

The certificate is valid for one year. A start in its last month makes a new one, and the warning comes back.

## 8. Remove everything
1. Run `reset`. It asks you to type `RESET`, then deletes the demo's data, passwords and certificate, and nothing else.
2. Remove the two images it built: `docker image rm alias-crm-host:demo alias-crm-demo-tools:demo`.
3. What stays: the downloaded database image (`postgres`, 18.6) and Docker's build cache, which can take several GB. Other projects on this computer may use both. To delete the unused build cache **of all projects**, type `docker builder prune`; their next build is then slower.

## 9. For developers
- Files: `deploy/compose.demo.yml`, `deploy/crm-host.Dockerfile`, `tools/Alias.DemoSetup`, `tools/Alias.HealthProbe`.
- **Secrets** are generated in the Docker volume `alias-crm-demo_secrets`, never in the repository folder. Each container mounts only the files of its own step. Anyone who can use Docker on this computer can read them.
- The two mock ERP values are new at each start. They are the only secrets in environment variables, because the host reads ERP credentials only from there. `docker inspect` shows them.
- Logs: `docker compose -p alias-crm-demo -f deploy/compose.demo.yml logs host`.
- The port is open on this computer only. With Docker Desktop, other containers on the same computer can reach it too (`host.docker.internal`).
- One demo per computer: every copy of the repository uses the same Docker project, `alias-crm-demo`.
