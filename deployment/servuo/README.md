# ServUO pub57 production deployment

This directory contains only deployment code and Linux compatibility patches.
It does not contain UO client data, world saves, credentials, private keys, or
passwords.

The installer clones official ServUO `pub57`, applies the checked patch,
installs the .NET SDK/runtime, runs the existing official `uo-patcher` for the
client data, builds for Linux, configures TCP 2593, systemd, UFW, and rotating
world backups. It intentionally stops before creating an administrator
password; that step is interactive and private. It records completed phases in
`/var/lib/servuo-install`; rerunning the same command preserves existing source,
partial client data, builds, and Saves and resumes the first incomplete phase.

The installer checks Ubuntu/x86_64, reports RAM and free disk, verifies .NET 11,
copies the required `System.Drawing.Common` Linux dependencies, sets the public
server address when discoverable, explicitly allows SSH 22 before enabling UFW,
and validates each backup archive. Recovery is manual and guarded by
`sudo /usr/local/sbin/servuo-restore-latest` while ServUO is stopped.

One-command install from the VPS after this branch is pushed:

```sh
curl -fsSL https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/install.sh | sudo bash
```

After installation, run the printed private administrator bootstrap command,
log in with MobileUO, use `CreateWorld`, save, and verify Imbuing, salvage,
and Runic Reforging before opening the shard to users.
