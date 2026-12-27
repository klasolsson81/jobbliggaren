#!/usr/bin/env bash
# Starts the CV reader the way CvFileReader does, in an image built from the Dockerfile that ships, on invented
# CVs (#2556).
#
#   cv-reader-in-image.sh <image> [docker run options]
#
# It fails when the reader does not start, does not answer in 20 s, or answers without the CV's sections.
# An ordinary CV and one with about as much text as a saved CV may hold (CvSize), each as PDF and DOCX. The times and the
# container's peak memory are printed for whoever changes a limit in PdfReaderLimits.
set -euo pipefail

image=${1:?usage: cv-reader-in-image.sh <image> [docker run options]}
shift
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

python3 - "$work" <<'PY'
import sys, zipfile, zlib

out = sys.argv[1]
job = ["Kock, Exempelbolaget AB", "2019 - 2024"]
ordinary = ["Anna Andersson", "anna@example.com", "Arbetslivserfarenhet", *job, "Lagade mat och planerade menyer.",
            "Utbildning", "Restaurangprogrammet, Exempelgymnasiet", "2011 - 2014", "Kompetenser", "Matlagning"]
largest = [*ordinary[:3], *job, *("Lagade mat nummer %d" % (1000 + i) for i in range(8600))]


def pdf(name, lines):
    pages = [lines[i:i + 190] for i in range(0, len(lines), 190)]
    kids = " ".join("%d 0 R" % (5 + 2 * i) for i in range(len(pages)))
    objects = [b"<</Type/Catalog/Pages 2 0 R>>", b"<</Type/Pages/Kids[%s]/Count %d>>" % (kids.encode(), len(pages)),
               b"<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>"]
    for page in pages:
        text = "BT /F1 3 Tf 4 TL 40 820 Td %s ET" % " ".join("(%s) Tj T*" % line for line in page)
        packed = zlib.compress(text.encode("ascii"))
        objects.append(b"<</Filter/FlateDecode/Length %d>>\nstream\n%s\nendstream" % (len(packed), packed))
        objects.append(b"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 3 0 R>>>>"
                       b"/Contents %d 0 R>>" % len(objects))
    body, offsets = b"%PDF-1.7\n", []
    for number, item in enumerate(objects, 1):
        offsets.append(len(body))
        body += b"%d 0 obj\n%s\nendobj\n" % (number, item)
    table = b"".join(b"%010d 00000 n \n" % offset for offset in offsets)
    end = b"trailer<</Size %d/Root 1 0 R>>\nstartxref\n%d\n%%%%EOF" % (len(objects) + 1, len(body))
    with open("%s/%s.pdf" % (out, name), "wb") as file:
        file.write(body + b"xref\n0 %d\n0000000000 65535 f \n" % (len(objects) + 1) + table + end)


def docx(name, lines):
    word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"
    office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
    package = "http://schemas.openxmlformats.org/package/2006"
    with zipfile.ZipFile("%s/%s.docx" % (out, name), "w", zipfile.ZIP_DEFLATED) as file:
        file.writestr("[Content_Types].xml",
                      '<Types xmlns="%s/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-'
                      'package.relationships+xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.open'
                      'xmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>' % package)
        file.writestr("_rels/.rels",
                      '<Relationships xmlns="%s/relationships"><Relationship Id="r" Type="%s/officeDocument" '
                      'Target="word/document.xml"/></Relationships>' % (package, office))
        file.writestr("word/document.xml", '<w:document xmlns:w="%s"><w:body>%s</w:body></w:document>' % (
            word, "".join("<w:p><w:r><w:t>%s</w:t></w:r></w:p>" % line for line in lines)))


for write in (pdf, docx):
    write("ordinary", ordinary)
    write("largest", largest)
PY
chmod -R a+rX "$work"

for file in "$work"/*; do
  name=$(basename "$file")
  kind=Docx
  case $name in *.pdf) kind=Pdf ;; esac
  # CvFileReader's environment and limits, and the container's own memory limit in deploy/docker-compose.yml.
  report=$(docker run --rm -i --network none --read-only --tmpfs /tmp --memory 1024m --memory-swap 1024m "$@" \
    -e DOTNET_GCHeapHardLimit=10000000 -e DOTNET_gcServer=0 -e DOTNET_gcConcurrent=0 \
    -e DOTNET_EnableDiagnostics=0 -e DOTNET_TieredPGO=0 --entrypoint bash "$image" -c '
      started=$(date +%s%N)
      timeout 20 dotnet /app/Jobbliggaren.PdfReader.dll "$1" > /tmp/answer
      code=$?
      elapsed=$(( ($(date +%s%N) - started) / 1000000 ))
      sections=missing
      grep -aq "\"organization\":\"Exempelbolaget AB\"" /tmp/answer && sections=found
      peak=$(( $(cat /sys/fs/cgroup/memory.peak 2>/dev/null || echo 0) / 1048576 ))
      echo "exit $code, sections $sections, $elapsed ms, peak $peak MB, answer $(stat -c %s /tmp/answer) bytes"
    ' reader "$kind" < "$file")
  echo "$name: $report"
  case $report in
    "exit 0, sections found, "*) ;;
    *) echo "::error::the CV reader in $image gave no sections for $name"; exit 1 ;;
  esac
done
