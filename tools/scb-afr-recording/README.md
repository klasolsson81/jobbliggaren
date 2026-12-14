# SCB API-key API: recorded responses for the tests

`record.sh` calls SCB's register API (`apiafr.scb.se`) and writes the responses the company-register
tests read into `tests/Jobbliggaren.Application.UnitTests/CompanyRegister/Fixtures/scb-afr/`. It is
run by hand, rarely: when the fixtures are first made, and when SCB's contract has changed.

## What it records

| Fixture | Endpoint | Stored |
|---|---|---|
| `api-info` | `api-info` | verbatim |
| `jurformkoder`, `kommunkoder`, `ftgstatkoder` | `kodtabeller/…` | verbatim |
| `reklamsparrtypkoder`, `telefonsparrtypkoder`, `epostsparrtypkoder` | `kodtabeller/…` | verbatim |
| `register-count` | `juridiskaenheter/count` | verbatim |
| `form-84-count` | `juridiskaenheter/juridiskform/84/count` | verbatim |
| `form-84-full` | `juridiskaenheter/juridiskform/84/full?limit=5000` | reduced |
| `form-84-page-1`, `form-84-page-2` | the same with `limit=5` and SCB's cursor | reduced |

Legal form 84 is the regions: public bodies, a few dozen of them. The script never requests legal
form 10, 91, 21, 31 or 49, the register unfiltered, a single entity by number or name, or a
workplace. Do not add such a call.

## What "reduced" means

`reduce-full-page.jq` runs on a page before it is written into the repository. In every row, `tel`,
`epost` and every member of `postAdress` keep their key and their JSON type and lose their value: a
string becomes `"REDUCED"`, a number `0`, and `null` stays `null`. Everything else in the row is as
SCB sent it. The unreduced response exists only in a private temp directory that is removed when
the script exits.

Each fixture has a `<name>.source.txt` beside it with the source line SCB's terms ask for (`Källa:
SCB` for a verbatim file, `Källa: SCB, egen bearbetning` for a reduced one), the date, the endpoint
and the SHA-256 of the raw response.

## The key

The key is Klas's own. It is read from a file, by default `~/.jbl-escrow/scb-afr-api-key.txt`, or
the path in `SCB_AFR_KEY_FILE`. The file holds the key alone on one line and lives outside every
repository; the script refuses a key file inside this one.

The script copies the key into a header file in the private temp directory and gives curl that
file. The key is on no command line and in no environment variable, and the script prints no
response body. Do not add `-v`, `--trace` or `set -x`.

## Running it

```bash
bash tools/scb-afr-recording/record.sh
```

It refuses to run between 01:45 and 04:45 UTC, when SCB updates its data. It waits a second between
calls and stops at the first answer that is not a 200, without printing it. Per call it prints the
fixture's name, the HTTP status, the byte count, the row count and the SHA-256.

Needs `bash`, `curl`, `jq` and `sha256sum`.
