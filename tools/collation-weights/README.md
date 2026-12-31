# Collation weights

Reads what every character weighs under every collation family off a SQL Server, by asking it to compare text, and writes [`Collation.Weights.txt`](../../src/SqlServerSimulator/Collation.Weights.txt), which the simulator compares by.
What the weights are, and why they are taken this way, is in [`docs/collations.md`](../../docs/collations.md#how-text-is-weighed).

```
export SQLCMD="sqlcmd -S <server> -U <user> -P <password> -C -d <a scratch database>"
python3 extract.py /tmp/weights          # about 6 minutes, creates and drops tables named cw_*
python3 pack.py /tmp/weights             # about 2 minutes
```

`extract.py` leaves a file per collation family, and per `SQL_` name for its `varchar` data, in the folder, some 60 MB, and passes over the names it finds there, so it can be stopped and started again.
Name one or more families behind the folder to read only those.

`pack.py` normalizes what it finds, tells each family by its changes to the table of its version, and reports a family whose accents don't add up.
The rules that no table shows — `ー` repeating a vowel, Hungarian `ssz`, a Thai vowel behind its consonant — are code, in `Collation.Windows.cs`; the letters a language writes with several characters are listed in `extract.py`, which was told them by a sweep of all pairs.
