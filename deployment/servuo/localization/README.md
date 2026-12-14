# Korean server localization patch

The direct-string patch is applied by the existing backed-up `update.sh` flow
through `apply-linux-patch.sh`. It changes only display text and preserves
server identifiers and packet formats. The Cliloc utility reads both raw and
BWT-compressed `Cliloc.enu` / `Cliloc.kor` files. It writes a UTF-8 JSON
candidate overlay containing only newly accepted IDs; it never rewrites the
original binary inputs or existing Korean translations.

Use the server's local data (no Cliloc binary is checked into this repository):

```sh
AUDIT=/tmp/audit_cliloc_ko.py
curl -fsSL https://raw.githubusercontent.com/yycrrsh11-code/ultima-style-online/servuo-production/deployment/servuo/localization/audit_cliloc_ko.py -o "$AUDIT"
python3 "$AUDIT" /srv/uo-client/Cliloc.enu /srv/uo-client/Cliloc.kor --output /tmp/Cliloc.ko-candidates.json
```

The report includes missing and duplicate IDs, candidate and preserved counts,
format-token differences, and malformed UTF-8 record counts. ServUO's UTF-8
replacement behavior is followed for audit comparison, while original bytes are
left untouched. Review any token differences before using translations.
