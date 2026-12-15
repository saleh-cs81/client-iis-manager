# IIS FTP Account Manager

A provisioning tool for a Windows hosting box, in three tabs:

| Tab | What it does |
|---|---|
| **FTP accounts** | FTP accounts where each one can only reach its own folder |
| **Web sites** | IIS web sites with their own application pool and content ACLs |
| **Databases** | SQL Server databases with a dedicated login per database |

Each tab is independent — you can create a database without touching IIS, or a web site
without creating an FTP account. All three share the log pane at the bottom, which records
every step of every operation.

Each tab reads its data the first time you open it rather than at startup, and is not
re-read on every tab switch — press its **Refresh** button when you want fresh state.

## FTP accounts

Creates FTP accounts on an IIS FTP site where **each account can only reach its own folder**.

One account = one local Windows user + one folder + an NTFS rule + an IIS virtual directory
at `/LocalUser/<username>` + an FTP authorization rule that names only that user. IIS user
isolation (`IsolateAllDirectories`) makes that virtual directory the user's `/`, so there is
no path they can type to climb out of it.

**The `LocalUser` level is not optional.** With user isolation, IIS resolves a local Windows
account's home directory to `<site root>\LocalUser\<username>` — never to
`<site root>\<username>`. A directory in the wrong place gives
`530 User cannot log in, home directory inaccessible` at sign-in even though every other
piece of configuration is correct. (Domain accounts would use `<domain>\<username>` instead;
this tool only creates local accounts, so `LocalUser` always applies.) The tool creates the
`LocalUser` folder itself, flags any account still sitting at the site root, and warns if the
folder goes missing.

VB.NET, WinForms — same stack as `ImapEmails`, but targeting **.NET Framework 4.7.2**
rather than 4.8, because the deployment server is Windows Server 2019 (build 17763), which
ships 4.7.2 and cannot install 4.8.1 at all. Nothing in the code needs a newer API. Retarget
to `net48` in the `.vbproj` if the server is ever upgraded.

---

## Requirements

- Windows with **IIS**. The **FTP Server** role service is needed only for the FTP tab — the
  tool warns and carries on without it.
- **SQL Server** on the same machine for the Databases tab. The tool connects to the local
  instance as the elevated Windows account running it, so that account must be a **sysadmin**
  on the instance. No SQL credentials are entered or stored anywhere. The tab is empty and
  says so if no instance is installed.
  - Windows Server: Server Manager → Add Roles → Web Server (IIS) → **FTP Server** (FTP Service + FTP Extensibility).
  - Windows 10/11 Pro: Windows Features → Internet Information Services → **FTP Server**, plus IIS Management Console.
- .NET Framework **4.7.2** runtime or newer (Server 2019 has it out of the box; check with
  `reg query "HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" /v Release` — you want
  461808 / `0x70BF0` or higher).
- The tool must run **on the FTP server itself**, elevated. The manifest forces a UAC prompt;
  creating local accounts and writing `applicationHost.config` both need it.

## Build

```bash
dotnet build "FtpAccountManager.vbproj" -c Release
```

Output lands in `bin\Release\net472\`. Deploy the whole folder — `Microsoft.Web.Administration.dll`
and the five small facade assemblies next to the exe are required at runtime.

## First run

1. Launch elevated. If IIS or the FTP role is missing, the tool says so and exits.
2. **Site setup…**
   - No FTP site yet? **New site…** creates one and immediately sets isolation to
     `IsolateAllDirectories` with basic authentication on and anonymous off.
   - Existing site? Check the three things that matter: user isolation must be
     `IsolateAllDirectories`, basic authentication **on**, anonymous **off**.
   - Set a **passive port range** (e.g. `50000`–`50100`) and press Apply. This is a
     server-wide setting and needs an FTPSVC restart — the tool offers to do it.
   - Behind NAT, put the public address in **External IP**.
3. Open the firewall: TCP **21** and the passive range you chose.
4. Back on the main window, **Add account**.

The main window shows warnings for any site-level condition that would stop accounts working,
and flags individual accounts in red when IIS, Windows and NTFS disagree.

## What "Add account" actually does

| Step | Where it lands |
|---|---|
| Local Windows user, password never expires | SAM |
| Added to the `FTPUsers` local group | SAM |
| Optional: deny console + Remote Desktop sign-in | LSA user-rights assignment |
| Folder created if missing | file system |
| Read-only or Modify rights for that user, inherited | NTFS ACL on the folder |
| `LocalUser` folder created under the site root if absent | file system |
| Virtual directory `/LocalUser/<username>` → that folder | `applicationHost.config` |
| `Allow` rule naming only that user, Read or Read+Write | `system.ftpServer/security/authorization` |

If any step fails the earlier ones are rolled back, so a failed attempt does not leave a
half-built account behind. A folder that already existed is never deleted by rollback.

Delete removes all of it. It asks separately before deleting the folder contents, and
defaults to keeping them.

## Firewall and passive mode

FTP needs a second connection for every transfer. In passive mode the server picks a port
from the passive range and tells the client to connect there, so **both** port 21 and the
whole passive range must be open. Behind NAT the server also has to advertise the public
address, which is what External IP does — otherwise it hands out a private `192.168.x.x`
address the client cannot reach and transfers hang after `PASV`.

## FTPS

Plain FTP sends the password in clear text. To require TLS:

1. Bind a certificate: IIS Manager → the FTP site → **FTP SSL Settings** → choose the
   certificate. (This tool does not manage certificates.)
2. Site setup → Control channel `SslRequire`, Data channel `SslRequire`.

Clients then connect with **explicit FTPS** (FTP over TLS on port 21). Note that SFTP is a
different protocol built on SSH — it is not FTP and IIS does not serve it.

## Web sites

**New web site** creates, in one go:

| Step | Where it lands |
|---|---|
| Content folder, if it does not exist | file system |
| Application pool named after the site, Integrated pipeline, `ApplicationPoolIdentity` | `applicationHost.config` |
| Site with an `http` binding `ip:port:host` | `applicationHost.config` |
| Root application assigned to that pool | `applicationHost.config` |
| Read + execute for `IIS AppPool\<pool>` and `IIS_IUSRS` on the folder | NTFS ACL |

Notes:

- **Write access is deliberately not granted.** Static content and ASP.NET only need read.
  If a specific folder takes uploads, grant write on that folder alone.
- **Host name** is what lets several sites share port 80. Leave it blank and the site answers
  on the port for every host name, which will collide with the next site you add.
- The binding is checked against every existing site first. IIS lets you create a duplicate
  `ip:port:host` and then fails silently at start; this refuses it up front.
- Deleting a site never touches the content folder. It offers to remove the application pool
  and keeps it automatically if another site still uses it.
- **HTTPS is not set up here.** Bind the certificate in IIS Manager → the site → Bindings.

## Let's Encrypt certificates

The **Let's Encrypt...** button on the Web sites tab drives [win-acme](https://www.win-acme.com/)
(`wacs.exe`). win-acme does the actual work — HTTP-01 validation, importing the certificate,
creating the HTTPS binding, and registering the scheduled task that renews it automatically.
This tool only builds a non-interactive command line and streams the output back.

`wacs.exe` is expected at `C:\wac\wacs.exe`. If it is somewhere else, browse to it once and
the path is remembered in `%ProgramData%\FtpAccountManager\settings.ini` along with the
contact e-mail address.

The generated command looks like this:

```
--target iis --siteid 7 --host arabiva.org,www.arabiva.org
--validation filesystem --webroot C:\inetpub\wwwroot\arabiva.org
--installation iis --accepttos --emailaddress admin@arabiva.org
--baseuri https://acme-staging-v02.api.letsencrypt.org/
```

**Staging is selected with `--baseuri`, never `--test`.** `--test` switches win-acme into test
*mode*, which adds interactive confirmations (`Try in default browser? (y/n*)`) even under
`--accepttos`. Those call `Console.ReadKey`, which throws the moment output is captured —
and win-acme reports the resulting failure as `Error preparing for challenge answer`, which
looks like a validation problem but is not. `--baseuri` reaches the same staging endpoint and
keeps the run unattended.

If a win-acme version ever prompts for something else, tick **Run in a console window** — it
gets a real console you can type into, at the cost of the output no longer appearing in the
dialog.

**The command box is editable.** win-acme renames arguments between versions (`--target`
became `--source` in 2.2, with the old name kept as an alias). If a future version rejects
something, edit the line and run it — no rebuild needed. *Reset command* restores the
generated version.

Before it can succeed:

- **Host names must resolve publicly to this server**, and port 80 must be reachable from the
  internet. Let's Encrypt connects inward to prove you control the name; there is no way
  around this on a private address.
- **The site needs a binding with a host header.** A bare `*:80:` binding has no name to
  certify — the dialog says so and the host list comes up empty.
- **Staging is on by default.** It issues an untrusted certificate but has generous rate
  limits. Live Let's Encrypt allows only **5 failed attempts per hour** for the same host
  name, which is easy to burn through while sorting out DNS. Get a clean staging run first,
  then clear the checkbox and run again.

Renewal is win-acme's scheduled task, not this tool — it runs daily and renews at about 60
days. Nothing here needs to stay running.

## Databases

**New database** creates the database and, by default, a dedicated SQL login mapped into it
as `db_owner` — the login your application connects as, so nothing has to run as `sa`. The
connection string is shown once on creation, with a *Copy to clipboard* option.

Notes:

- **The instance must allow SQL authentication.** A SQL login on a Windows-auth-only instance
  can be created but can never sign in. The tab detects this and shows a warning telling you
  to switch to *SQL Server and Windows Authentication mode* in SSMS (Server Properties →
  Security) and restart the service.
- **Passwords are never stored.** *Copy connection string* on an existing database emits
  `Password=<password>` as a placeholder. Use *Reset login password* to issue a new one.
- Database and login names are validated against `^[A-Za-z_][A-Za-z0-9_]{0,62}$` and then
  bracket-quoted before they reach T-SQL. Anything with a quote, semicolon or space is
  rejected rather than escaped.
- If the login step fails, the database is dropped again — a failed create leaves nothing.
- **Drop** closes open sessions first (`SET SINGLE_USER WITH ROLLBACK IMMEDIATE`), otherwise
  the drop fails whenever anything is still connected. It offers to drop the mapped login too.
  System databases are never listed.

## Security notes

- **Deny interactive logon** grants `SeDenyInteractiveLogonRight` and
  `SeDenyRemoteInteractiveLogonRight`. It deliberately does **not** touch
  `SeDenyNetworkLogonRight`: IIS FTP basic authentication uses a network logon, so denying
  that would lock the account out of FTP as well. If you harden further by hand, leave
  network logon alone.
- The "Block console and Remote Desktop sign-in" checkbox in Site setup applies the same
  two rights to the whole `FTPUsers` group, which is the tidier way to manage it once you
  have several accounts.
- Isolation is enforced twice over: IIS confines the user to their virtual directory, and
  the NTFS ACL means even a bug in the IIS rules would not open another account's folder.
  Do not grant these accounts rights anywhere else.
- Passwords are generated with `RandomNumberGenerator` (16 chars, mixed classes) and are
  never stored by the tool. Reset issues a new one; there is no way to read the old one back.

## Troubleshooting

| Symptom | Cause |
|---|---|
| `530 User cannot log in, home directory inaccessible` | The virtual directory is not at `/LocalUser/<username>`, or isolation is not `IsolateAllDirectories`. The grid flags both — an account created by a pre-1.2.0 build sits at the site root and must be deleted and re-created. |
| `530 Login incorrect` | Basic authentication is off, or the account is disabled, or the client needs `SERVER\username` (the tool sets `defaultLogonDomain` to avoid this, but not every FTP schema version has that attribute — the log says if it could not). |
| `550 Access is denied` on upload | Account is Read only, at the IIS rule or the NTFS ACL. Use **Access → Read / Write**. |
| Directory listing hangs after `PASV` | Passive range not set, not open in the firewall, or External IP not set behind NAT. |
| Changes to the passive range do nothing | FTPSVC was not restarted. |

## Status

Built and unit-checked against a machine **without** IIS: the account validation, password
generation, SID resolution, NTFS ACL reader and the LSA rights P/Invoke were exercised
directly; the `Microsoft.Web.Administration` calls compile but have not been run against a
live IIS. Expect to shake out small things on first use on the real server — the log pane at
the bottom of the main window records every step.
