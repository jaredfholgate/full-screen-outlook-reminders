# Publish Into Focus at `infofocus.app`

The repository does not duplicate the README. `tools/Build-Pages.ps1` creates the
Jekyll source from the current `README.md` and copies only images referenced by
that file. Pull requests build and validate the site without publishing it.

Publishing is a manual `GitHub Pages` workflow run on `main`. It intentionally
does not enable Pages, set the repository custom domain, change DNS, or deploy
from a pull request.

## One-time GitHub setup

1. In your GitHub profile settings, open **Pages**, add `infofocus.app`, and keep
   the generated TXT verification record.
1. At the DNS provider, create the exact verification record GitHub displays.
   For the `jaredfholgate` account, its name is
   `_github-pages-challenge-jaredfholgate.infofocus.app`; use the value GitHub
   generates, then verify the domain in the profile settings.
1. In `jaredfholgate/into-focus`, open **Settings > Pages**, select **GitHub
   Actions** as the source, and save `infofocus.app` as the custom domain.
1. Run the `GitHub Pages` workflow manually from `main`.
1. After GitHub provisions the certificate, enable **Enforce HTTPS**.

## DNS records

Create all four apex `A` records:

```text
@  A  185.199.108.153
@  A  185.199.109.153
@  A  185.199.110.153
@  A  185.199.111.153
```

Optional IPv6 support uses:

```text
@  AAAA  2606:50c0:8000::153
@  AAAA  2606:50c0:8001::153
@  AAAA  2606:50c0:8002::153
@  AAAA  2606:50c0:8003::153
```

To keep `www.infofocus.app` as a redirect target, add:

```text
www  CNAME  jaredfholgate.github.io.
```

Remove conflicting provider parking records or wildcard records at these names.
Keep the GitHub verification TXT record. If the zone has CAA records, include
`letsencrypt.org`.

As of 15 December 2026, public DNS queries return NXDOMAIN for
`infofocus.app`; the domain must be registered/delegated and the DNS zone must
exist before these records can propagate. DNS and certificate propagation can
take up to 24 hours.
