# Korean server localization patch

The direct-string patch is applied by the existing backed-up `update.sh` flow
through `apply-linux-patch.sh`. It changes only display text and preserves
server identifiers and packet formats. The Cliloc utility is read-only for the
provided binary inputs; `--output` writes a separate JSON candidate overlay,
and existing Korean IDs are never overwritten.

Use the actual installed files on the VPS:

```sh
python3 audit_cliloc_ko.py /srv/uo-client/Cliloc.enu /srv/uo-client/Cliloc.kor \
  --output /srv/uo-client/Cliloc.ko-candidates.json
```

Keep the original binary files outside the public Git repository. Review the
candidate overlay before distributing it; the tool reports source counts,
missing IDs, existing translations, candidate translations, and format-variable
differences. Direct server strings are applied only by a later successful
server update; this repository commit itself does not touch the running service.
