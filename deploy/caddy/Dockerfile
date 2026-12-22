# Jobbliggaren edge image. Build context: this directory.
#
# The Caddyfile is baked in rather than bind-mounted so the edge configuration is
# pinned to an image digest and travels with the same reconcile-pull as everything
# else — a mounted file would drift independently of the tag the box runs.
#
# CADDY IS COMPILED HERE RATHER THAN TAKEN FROM THE PUBLISHED TAG, and it is a repair
# rather than a preference. The blocking scanner measured five HIGH advisories in
# `usr/bin/caddy` on `caddy:2-alpine` — three in the Go stdlib it was built with, two in
# `x/text` and `grpc`. Moving to a newer published tag was not an option: measured
# 2026-08-05, `caddy:2-alpine` resolved to 2.11.4 and that was the latest upstream release.
# That measurement is why compiling was chosen; it is not a standing claim, and it stops
# being the question at all now that the binary no longer comes from the tag.
#
# THE VERSION IS PINNED HERE AND NOTHING PROPOSES BUMPS FOR IT. `FROM caddy:2-alpine` no
# longer decides the caddy version — the COPY below overwrites it — so a Dependabot
# base-image bump moves the base layer and not the binary. Raising `v2.11.4` is a manual
# act, and Caddy ships security fixes in patch releases. The gap is registered on the
# `/deploy/caddy` entry in .github/dependabot.yml.
#
# ADR 0065 Amendment 2026-07-28 Beslut 1: repair outranks acceptance, and an advisory may
# be accepted only when no dependency-level fix EXISTS — demonstrated, not asserted. Both
# fixes exist. The builder image carries a Go toolchain new enough for the stdlib three,
# and the others are requires with no `replace` anywhere in caddy's
# go.mod, so under Minimal Version Selection a require in the main module raises them.
# (An earlier version of this file called them "pinned" and concluded they were
# unrepairable. That was reasoned, not measured, and it was wrong: a require is a floor.)
#
# THE TRADE IS REAL AND IS NAMED: this replaces an upstream-signed binary from a published
# tag with our own, carrying dependency versions upstream never tested together. It is
# taken because the alternative is knowingly shipping five HIGH advisories on the only
# internet-facing process in the stack, behind no CDN and no WAF.
FROM caddy:2-builder-alpine AS build

# --output writes to a path nothing else creates. The builder's own stock caddy sits at
# /usr/bin/caddy, so producing there — or relying on the WORKDIR default, which is that
# same directory — means a build that fails to produce a binary still yields a working
# image built from the stock one, with the advisories back. Writing to /out makes
# that a hard COPY error.
#
# --with, not --replace: --with adds a require. --replace is a ceiling and would hold these
# versions down if caddy later required newer ones.
#
# The x/crypto and x/net entries name a PACKAGE, not the module root, and the asymmetry is
# deliberate. Measured 2026-09-02: `--with golang.org/x/crypto@v0.55.0` fails the build with
# `cannot find module providing package golang.org/x/crypto` — that root carries no .go
# files, so the blank import xcaddy writes has nothing to bind. The x/net root carries none
# either. `go get` resolves a package to its containing module and go.mod can only require
# modules, so the require written is still the module's.
#
# x/net is raised for CVE-2026-78669 (HIGH, an HTTP/2 SETTINGS denial of service), fixed in
# v0.60.0. Measured 2026-10-10: this build otherwise resolves v0.58.0, and caddy v2.11.5 to
# v2.11.7 still require v0.59.0, so a newer tag would not close it. v0.60.0 needs Go 1.26;
# the builder image carried Go 1.27.2 on that date.
#
# klauspost/compress is raised for CVE-2026-63209 (HIGH, a denial of service through an
# integer overflow in dictionary processing), fixed in v1.18.7. Trivy measured v1.18.6 in
# this build's binary on 2026-10-23. The module root carries Go files, so it binds as is.
#
# Trivy measured two more HIGH in this build's binary on 2026-11-20: go-jose v4.1.4
# (CVE-2026-116587, a denial of service), fixed in v4.1.6, and x/net v0.60.0
# (CVE-2026-78661, a denial of service in x/net/html), fixed in v0.62.0. go-jose's v4 root
# carries Go files, so it binds as is; x/net keeps its http2 package entry, raised.
#
# klauspost/compress is raised again for CVE-2026-116591 (HIGH, in its zstd package), fixed in
# v1.20.2. Trivy measured v1.18.7 in the published image on 2026-12-11.
#
# Trivy measured two more HIGH in this build's binary on 2026-12-22: go-chi/chi v5.2.5
# (GHSA-rjr7-jggh-pgcp, IP spoofing through its RealIP middleware), fixed in v5.3.0, and
# x/net v0.62.0 (CVE-2026-97044, a denial of service), fixed in v0.64.0.
#
# grpc-gateway/v2 is raised for CVE-2026-37236 (CRITICAL, an access control bypass through the
# X-HTTP-Method-Override header), fixed in v2.29.0. Trivy measured v2.28.0 in this build's
# binary on 2026-12-22. Its v2 root carries no Go files, so the entry names the runtime package,
# and the version is given as v2.29.0's commit: xcaddy appends /v2 to a path that does not end
# in it when the version is a v2 tag, and that package does not exist.
RUN mkdir -p /out \
    && xcaddy build v2.11.4 \
      --output /out/caddy \
      --with golang.org/x/text@v0.39.0 \
      --with google.golang.org/grpc@v1.83.2 \
      --with golang.org/x/crypto/bcrypt@v0.55.0 \
      --with golang.org/x/net/http2@v0.64.0 \
      --with github.com/klauspost/compress@v1.20.2 \
      --with github.com/go-jose/go-jose/v4@v4.1.6 \
      --with github.com/go-chi/chi/v5@v5.3.0 \
      --with github.com/grpc-ecosystem/grpc-gateway/v2/runtime@ba9b55c1c15c84633be18c45463e123f31a5e999

FROM caddy:2-alpine AS runtime

# The base layer's own OS packages still need patching: the published tag is not rebuilt
# when alpine ships a fix, so c-ares, curl and libcurl arrive stale. This closes the class
# that has a fix available upstream.
RUN apk --no-cache upgrade

COPY --from=build /out/caddy /usr/bin/caddy

COPY Caddyfile /etc/caddy/Caddyfile
