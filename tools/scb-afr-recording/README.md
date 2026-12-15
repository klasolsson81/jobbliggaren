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
form 10, 21, 22, 31, 49 or 91, the register unfiltered, a single entity by number or name, or a
workplace. Do not add such a call.

## What "reduced" means

`reduce-full-page.jq` runs on a page before it is written into the repository. In every row, `tel`,
`epost` and every member of `postAdress` keep their key and their JSON type and lose their value: a
string becomes `"REDUCED"`, a number `0`, and `null` stays `null`. Everything else in the row is as
SCB sent it. The unreduced response exists only in a temp directory that is removed when the script
exits.

## What is checked before anything is written

Every response is fetched and checked first, and the fixtures are moved into the repository in one
step at the end. A response that fails its check stops the script with a fixed line, and no fixture
is written. jq's own output is discarded, because a jq error can quote its input.

| Answer | Check | It must be |
|---|---|---|
| a count | `check-count.jq` | at most 4 096 bytes; exactly `count` (a whole number) and `path` |
| a code table | `check-code-table.jq` | a non-empty list of objects with `kod` and `klartext` only |
| `api-info` | `check-api-info.jq` | `apiNamn` and `senasteUppdateringsDatum` only |
| a page, as sent | `check-page.jq` | `jes` and `pagination` only; every row carries only the members SCB's contract names, has `jurform` 84, an org.nr whose third digit is 2 or above, and a `peOrgNr` that begins with 16 |
| a page, reduced | `check-reduced-page.jq` | the same, and every leaf under `tel`, `epost` and `postAdress` is `"REDUCED"`, `0`, `null` or a boolean |

Every answer must also be exactly one JSON text with no key given twice, since a verbatim fixture is
stored byte for byte and jq would otherwise judge less than what is stored.

So a page that SCB misroutes, or a row of a natural person, never reaches the repository, reduced
or not.

Each fixture has a `<name>.source.txt` beside it with the source line SCB's terms ask for (`Källa:
SCB` for a verbatim file, `Källa: SCB, egen bearbetning` for a reduced one), the date, the endpoint
and the SHA-256 of the raw response.

## The key

The key is Klas's own. It is read from a file, by default `~/.jbl-escrow/scb-afr-api-key.txt`, or
the path in `SCB_AFR_KEY_FILE`. The file holds the key alone on one line, with no byte-order
mark, and lives outside every git repository; the script refuses a file that does not.

The script copies the key into a header file in the temp directory and gives curl that file. The
directory's access is set to this account alone (`chmod` on a POSIX file system, `icacls` on
Windows). The key is on no command line and in no environment variable, and the script prints no
response body. curl runs with `-q`, so no curlrc is read, with the protocol pinned to https, and it
follows no redirect. Do not add `-v`, `--trace`, `-L` or `set -x`.

## Running it

```bash
bash tools/scb-afr-recording/record.sh
```

Run it in the foreground. It refuses to run between 01:45 and 04:45 UTC, when SCB updates its data.
It waits a second between calls and stops at the first answer that is not a 200, without printing
it. Per call it prints the fixture's name, the HTTP status, the byte count, the row count and the
SHA-256.

The fixtures are complete only when the script has printed `Done` and returned 0. On any other exit
code it has written none.

Needs `bash`, `curl`, `jq`, `sha256sum` and `git`.
