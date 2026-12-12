# Sources of the real-text normalization examples

Every row of `examples.tsv` with the status `real-labeled` or `model-authored` names a source id in its
`source` column; this file records each source id with its location and license basis. Rows are sentences
(sometimes shortened) from the sources, extracted for the examples; the source documents themselves are not part of
this repository. Retrieval date of every web source: 2026-12-11.

- US federal government works are in the public domain in the United States (17 U.S.C. 105).
- Project Gutenberg books are US public domain; no Project Gutenberg license text or boilerplate is included.
- Repository documents are MIT licensed (see `LICENSE`).
- `model-authored` sentences were written for this file and carry the repository license.

## NASA (US federal government works)

All pages were fetched from nasa.gov / science.nasa.gov on 2026-12-11. NASA-authored web text is a US federal government
work and is in the public domain under 17 U.S.C. 105 (NASA media usage guidelines: NASA content is generally not
copyrighted). Only NASA-authored body text, captions, headlines and boilerplate were used; image credits to third

Rows: 235 in total (`nasa-1.tsv` 45, `nasa-2.tsv` 57, `nasa-3.tsv` 62, `nasa-4.tsv` 41, `nasa-5.tsv` 30).

- **NASA-sls** - "Space Launch System" reference page. <https://www.nasa.gov/reference/space-launch-system/> - NASA.
  44 rows.
- **NASA-artemis-ii** - "Artemis II: NASA's First Crewed Lunar Flyby in 50 Years" mission page, including captions and
  the headlines in its related-links panels. <https://www.nasa.gov/mission/artemis-ii/> - NASA. 12 rows (some headlines
  come from the shared related-news panel that also appears on other pages).
- **NASA-iss** - "International Space Station" overview page. <https://www.nasa.gov/international-space-station/> -
  NASA. 23 rows.
- **NASA-roman** - news release "NASA Releases First Images From Nancy Grace Roman Space Telescope".
  <https://www.nasa.gov/news-release/nasa-releases-first-images-from-nancy-grace-roman-space-telescope/> - NASA. 41
  rows.
- **NASA-roman-launch** - news release "NASA's Dark Universe-Seeking Nancy Grace Roman Space Telescope Launches".
  <https://www.nasa.gov/news-release/nasas-dark-universe-seeking-nancy-grace-roman-space-telescope-launches/> - NASA.
  22 rows.
- **NASA-europa-clipper** - "NASA's Europa Clipper Snaps Earth Images on Way to Jupiter's Icy Moon".
  <https://www.nasa.gov/missions/europa-clipper/nasas-europa-clipper-snaps-earth-images-on-way-to-jupiters-icy-moon/> -
  NASA. 17 rows.
- **NASA-crs25** - "NASA's Northrop Grumman CRS-25 Mission Overview".
  <https://www.nasa.gov/missions/station/nasas-northrop-grumman-crs-25-mission-overview/> - NASA. 21 rows.
- **NASA-dragonfly** - news release "Send Your Name to Titan Aboard NASA's Dragonfly Mission".
  <https://www.nasa.gov/news-release/send-your-name-to-titan-aboard-nasas-dragonfly-mission/> - NASA. 6 rows.
- **NASA-iss-blog** - Space Station blog, "Space Health, Cancer Treatments, Lunar Construction Top Research Schedule"
  (2026-12-09).
  <https://www.nasa.gov/blogs/spacestation/2026/12/09/space-health-cancer-treatments-lunar-construction-top-research-schedule/>
  - NASA. 10 rows.
- **NASA-infra** - "NASA's Space Station Research Advances Future Moon, Mars Infrastructure".
  <https://www.nasa.gov/missions/station/iss-research/nasas-space-station-research-advances-future-moon-mars-infrastructure/>
  - NASA. 9 rows.
- **NASA-reactor** - "NASA Seeks Partners to Design First Nuclear Reactor for the Moon".
  <https://www.nasa.gov/directorates/rtmd/nasa-seeks-partners-to-design-first-nuclear-reactor-for-the-moon/> - NASA.
  11 rows.
- **NASA-voyager** - Voyager blog "NASA's Voyager 1 Sending Data to Earth Again" (2026-12-10).
  <https://science.nasa.gov/blogs/voyager/2026/12/10/nasas-voyager-1-sending-data-to-earth-again/> - NASA/JPL. 7 rows.
- **NASA-bennu** - "NASA's Asteroid Bennu Sample Yields Phosphorous Critical for Life".
  <https://science.nasa.gov/missions/osiris-rex/asteroid-bennu-sample-phosphourous-critical-for-life/> - NASA. 12 rows.

Conversion notes: curly quotes and apostrophes were converted to straight ones; em and en dashes and the non-breaking
hyphen were kept as in the source. Sentences were trimmed to a clause in some rows; the normalizable parts are verbatim.
About 25 rows are deliberate no-change controls (tag `plain`).

## NOAA and National Weather Service (US federal government works)

All items: US federal government works (NOAA/NWS/NCEI), public domain under 17 U.S.C. 105. Retrieved 2026-12-11.

### NOAA-LWX-AFD

- Title: Area Forecast Discussion, NWS Baltimore MD/Washington DC (issued 258 PM EST Fri Dec 11 2026)
- URL: <https://api.weather.gov/products/types/AFD/locations/LWX> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 33 (includes WMO heading row)

### NOAA-LWX-ZFP

- Title: Zone Forecast Product, NWS Baltimore MD/Washington DC (356 PM EST Fri Dec 11 2026)
- URL: <https://api.weather.gov/products/types/ZFP/locations/LWX> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 13

### NOAA-LWX-HWO

- Title: Hazardous Weather Outlook, NWS Baltimore MD/Washington DC (137 PM EST Fri Dec 11 2026)
- URL: <https://api.weather.gov/products/types/HWO/locations/LWX> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 8

### NOAA-LWX-PNS

- Title: Public Information Statement (snowfall reports), NWS Baltimore MD/Washington DC (1115 AM EST Fri Dec 11 2026)
- URL: <https://api.weather.gov/products/types/PNS/locations/LWX> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 7

### NOAA-LWX-SPS

- Title: Special Weather Statement, NWS Baltimore MD/Washington DC (257 PM EST Fri Dec 11 2026)
- URL: <https://api.weather.gov/products/types/SPS/locations/LWX> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 6

### NOAA-LWX-CWF

- Title: Coastal Waters Forecast, NWS Baltimore MD/Washington DC (357 PM EST Fri Dec 11 2026)
- URL: <https://api.weather.gov/products/types/CWF/locations/LWX> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 14

### NOAA-MFL-CWF

- Title: Coastal Waters Forecast for Florida, NWS Miami FL (241 PM EST Fri Dec 11 2026)
- URL: <https://api.weather.gov/products/types/CWF/locations/MFL> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 10

### NOAA-LWX-CLI

- Title: Climate Report (daily climate summary), Washington National DC, NWS Baltimore MD/Washington DC (436 PM EST Fri
  Dec 11 2026)
- URL: <https://api.weather.gov/products/types/CLI/locations/DCA> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 21

### NOAA-LWX-CF6

- Title: Preliminary Local Climatological Data (WS Form F-6), Washington National DC, December 2026
- URL: <https://api.weather.gov/products/types/CF6/locations/DCA> (latest product)
- Publisher: National Weather Service, NOAA. Rows: 7

### NOAA-NHC-Fay-TCP

- Title: Post-Tropical Cyclone Fay Advisory Number 39 (public advisory, TCPAT1)
- URL: <https://www.nhc.noaa.gov/text/MIATCPAT1.shtml> (page as retrieved)
- Publisher: National Hurricane Center, NWS/NOAA. Rows: 17

### NOAA-NHC-Fay-TCD

- Title: Post-Tropical Cyclone Fay Discussion Number 39 (TCDAT1)
- URL: <https://www.nhc.noaa.gov/text/refresh/MIATCDAT1+shtml/> (page as retrieved)
- Publisher: National Hurricane Center, NWS/NOAA. Rows: 8

### NOAA-API-alerts

- Title: Active NWS alerts (High Wind Watch/Warning, Storm Warning, Winter Storm Warning/Watch, Flood Warning,
  Freeze Watch/Warning, Heavy Freezing Spray Warning) from several forecast offices
- URL: <https://api.weather.gov/alerts/active?severity=Severe> (one example per event type)
- Publisher: National Weather Service, NOAA. Rows: 33

### NOAA-NCEI-US-oct2025

- Title: Assessing the U.S. Temperature and Precipitation Analysis in October 2025 (published 2025-11-20)
- URL: <https://www.ncei.noaa.gov/news/national-climate-202510>
- Publisher: NOAA National Centers for Environmental Information. Rows: 14

### NOAA-NCEI-US-nov2026

- Title: Monitoring U.S. Temperature and Precipitation in November 2026 (published 2026-12-08)
- URL: <https://www.ncei.noaa.gov/news/national-climate-202611>
- Publisher: NOAA National Centers for Environmental Information. Rows: 28

### NOAA-NCEI-global-nov2026

- Title: Monitoring Global Temperature and Precipitation in November 2026
- URL: <https://www.ncei.noaa.gov/news/global-climate-202611>
- Publisher: NOAA National Centers for Environmental Information. Rows: 18

Total: 237 rows in `noaa-1.tsv` .. `noaa-4.tsv`.

Not fetched: noaa.gov news releases (CloudFront returned 403), NCEI monthly-report pages (JavaScript-rendered, no
text); the NCEI news summaries above were used instead. No tides/ocean pages used.

## NIST and USGS (US federal government works)

All documents were retrieved 2026-12-11. Basis for every source: US federal government work, public domain
(17 U.S.C. 105). Page text was converted from HTML to plain text for reading; markup superscripts that the conversion
flattened (m², ft³/s, 10³⁰) were restored as Unicode, and footnote markers were removed.

### NIST-pqc-fips-news

- Title: NIST Releases First 3 Finalized Post-Quantum Encryption Standards (news release, August 13, 2024)
- URL: <https://www.nist.gov/news-events/news/2024/08/nist-releases-first-3-finalized-post-quantum-encryption-standards>
- Publisher: National Institute of Standards and Technology (NIST)
- Rows: 22 (`nistusgs-1.tsv`)

### NIST-si-units

- Title: SI Units
- URL: <https://www.nist.gov/pml/owm/metric-si/si-units>
- Publisher: NIST Physical Measurement Laboratory, Office of Weights and Measures
- Note: page images carry other credits (Adobe Stock, Montana PBS); only NIST-authored text was used
- Rows: 17 (`nistusgs-1.tsv`)

### NIST-leap-seconds

- Title: Leap second and UT1-UTC information
- URL: <https://www.nist.gov/pml/time-and-frequency-division/time-realization/leap-seconds>
- Publisher: NIST Time and Frequency Division
- Rows: 15 (`nistusgs-1.tsv`)

### NIST-dst-rules

- Title: Daylight Saving Time Rules
- URL: <https://www.nist.gov/pml/time-and-frequency-division/popular-links/daylight-saving-time-dst>
- Publisher: NIST Time and Frequency Division
- Rows: 14 (`nistusgs-1.tsv`)

### NIST-sp800-63b

- Title: NIST Special Publication 800-63B, Digital Identity Guidelines: Authentication and Authenticator Management
  (online edition)
- URL: <https://pages.nist.gov/800-63-4/sp800-63b.html>
- Publisher: NIST
- Rows: 50 (`nistusgs-2.tsv`)

### USGS-eq-magnitude

- Title: Earthquake Magnitude, Energy Release, and Shaking Intensity
- URL: <https://www.usgs.gov/programs/earthquake-hazards/earthquake-magnitude-energy-release-and-shaking-intensity>
- Publisher: U.S. Geological Survey, Earthquake Hazards Program
- Note: figure credits mention IRIS ("some content may have restrictions"); only the page's own text was used
- Rows: 29 (`nistusgs-3.tsv`)

### USGS-streamflow

- Title: Streamflow and the Water Cycle (Water Science School)
- URL: <https://www.usgs.gov/special-topics/water-science-school/science/streamflow-and-water-cycle>
- Publisher: U.S. Geological Survey, Water Science School
- Note: the cited Gleick (1996) reference line is a bibliographic fact, not a reproduction of that work
- Rows: 20 (`nistusgs-3.tsv`)

### USGS-eq-feed

- Title: USGS earthquake event titles (GeoJSON feed, events M 5.5 and larger, December 2026)
- URL:
  <https://earthquake.usgs.gov/fdsnws/event/1/query?format=geojson&starttime=2026-11-01&minmagnitude=5.5&limit=15&orderby=time>
- Publisher: U.S. Geological Survey, ANSS Comprehensive Catalog (event title/place strings)
- Rows: 8 (`nistusgs-3.tsv`)

### NIST-writing-si

- Title: Writing with SI (Metric System) Units
- URL: <https://www.nist.gov/pml/owm/writing-si-metric-system-units>
- Publisher: NIST Physical Measurement Laboratory, Office of Weights and Measures
- Rows: 29 (`nistusgs-4.tsv`)

### NIST-its

- Title: NIST Internet Time Service (ITS)
- URL: <https://www.nist.gov/pml/time-and-frequency-division/time-distribution/internet-time-service-its>
- Publisher: NIST Time and Frequency Division
- Rows: 51 (`nistusgs-4.tsv`)

## BLS, Federal Register and CDC (US federal government works)

All documents are works of the US federal government, public domain under 17 U.S.C. 105. Retrieved 2026-12-11.
Sentences were copied as written (trimmed to clauses in places); markup residue such as `<INF>` subscripts, `[micro]`,
footnote symbols and the doubled grave/apostrophe quote marks of the Federal Register text was converted.
Part files: `cdcblsfr-1.tsv` (BLS), `cdcblsfr-2.tsv` (Federal Register), `cdcblsfr-3.tsv` (CDC MMWR).

### BLS-empsit-2026-11

- Title: The Employment Situation - November 2026 (USDL-26-1747)
- URL: <https://www.bls.gov/news.release/empsit.nr0.htm>
- Publisher: U.S. Bureau of Labor Statistics, U.S. Department of Labor
- Basis: US federal government work, public domain, 17 U.S.C. 105
- Retrieved: 2026-12-11; rows: 32

### BLS-cpi-2026-11

- Title: Consumer Price Index - November 2026 (USDL-26-1764)
- URL: <https://www.bls.gov/news.release/cpi.nr0.htm>
- Publisher: U.S. Bureau of Labor Statistics, U.S. Department of Labor
- Basis: US federal government work, public domain, 17 U.S.C. 105
- Retrieved: 2026-12-11; rows: 39

### FR-2026-24000

- Title: Medicare, Medicaid, and Children's Health Insurance Programs; Provider Enrollment Application Fee Amount for
  Calendar Year 2027 (91 FR, Nov. 25, 2026, FR Doc. 2026-24000)
- URL: <https://www.federalregister.gov/documents/full_text/text/2026/11/25/2026-24000.txt>
- Publisher: Centers for Medicare & Medicaid Services, HHS (via Federal Register / GPO)
- Basis: US federal government work, public domain, 17 U.S.C. 105
- Retrieved: 2026-12-11; rows: 33

### FR-2026-23604

- Title: Medicare Program; CY 2027 Part A Premiums for the Uninsured Aged and for Certain Disabled Individuals Who Have
  Exhausted Other Entitlement (91 FR, Nov. 19, 2026, FR Doc. 2026-23604)
- URL: <https://www.federalregister.gov/documents/full_text/text/2026/11/19/2026-23604.txt>
- Publisher: Centers for Medicare & Medicaid Services, HHS (via Federal Register / GPO)
- Basis: US federal government work, public domain, 17 U.S.C. 105
- Retrieved: 2026-12-11; rows: 24

### FR-2026-24939

- Title: Phasedown of Hydrofluorocarbons: Excluding Road and Intermodal Container Transport Refrigeration Units From the
  Hydrofluorocarbon Leak Repair Requirements (91 FR, Dec. 9, 2026, FR Doc. 2026-24939)
- URL: <https://www.federalregister.gov/documents/full_text/text/2026/12/09/2026-24939.txt>
- Publisher: Environmental Protection Agency (via Federal Register / GPO)
- Basis: US federal government work, public domain, 17 U.S.C. 105
- Retrieved: 2026-12-11; rows: 25

### FR-2026-25189

- Title: Air Plan Approval; OR; Klamath Falls PM2.5 Redesignation to Attainment and Maintenance Plan (91 FR, Dec. 11,
  2026, FR Doc. 2026-25189)
- URL: <https://www.federalregister.gov/documents/full_text/text/2026/12/11/2026-25189.txt>
- Publisher: Environmental Protection Agency (via Federal Register / GPO)
- Basis: US federal government work, public domain, 17 U.S.C. 105
- Retrieved: 2026-12-11; rows: 34

### FR-2026-24756

- Title: Agency Information Collection Activities: Proposed Collection; Comment Request (CMS-10102, CMS-10340 and
  CMS-10452) (91 FR, Dec. 7, 2026, FR Doc. 2026-24756)
- URL: <https://www.federalregister.gov/documents/full_text/text/2026/12/07/2026-24756.txt>
- Publisher: Centers for Medicare & Medicaid Services, HHS (via Federal Register / GPO)
- Basis: US federal government work, public domain, 17 U.S.C. 105
- Retrieved: 2026-12-11; rows: 13

### CDC-mm7301a1

- Title: Topical Antifungal Prescribing for Medicare Part D Beneficiaries - United States, 2021 (MMWR Weekly, Jan. 11,
  2024, 73(1);1-5)
- URL: <https://www.cdc.gov/mmwr/volumes/73/wr/mm7301a1.htm>
- Publisher: Centers for Disease Control and Prevention, Morbidity and Mortality Weekly Report
- Basis: US federal government work, public domain, 17 U.S.C. 105 (text only; no third-party figures or tables used)
- Retrieved: 2026-12-11 (via web_fetch; direct download was denied by the CDN); rows: 30

### CDC-mm7310a1

- Title: Outbreak Linked to Morel Mushroom Exposure - Montana, 2023 (MMWR Weekly, Mar. 14, 2024, 73(10);219-224)
- URL: <https://www.cdc.gov/mmwr/volumes/73/wr/mm7310a1.htm>
- Publisher: Centers for Disease Control and Prevention, Morbidity and Mortality Weekly Report
- Basis: US federal government work, public domain, 17 U.S.C. 105 (text only; the corresponding author's email is
  printed in the report)
- Retrieved: 2026-12-11 (via web_fetch); rows: 32

## Project Gutenberg books: Doyle and Verne

Only the body text of the books (the story text between the Project Gutenberg start and end markers) was used; no
Project Gutenberg header, footer, license or catalog text appears in any row. Rows keep the real typography (curly
quotes, em dashes, £); the italics markup `_x_` in the Gutenberg text was removed from inputs, and a bracketed footnote
marker (`[1]`) is kept in one input and dropped in its ideal.

### PG103-verne-80days

- Title: *Around the World in Eighty Days*, Jules Verne, English translation by George M. Towle (1873)
- URL: <https://www.gutenberg.org/cache/epub/103/pg103.txt> (Project Gutenberg eBook #103)
- Publisher/author: Project Gutenberg; Jules Verne (1828-1905); translator George M. Towle (1840-1893)
- License/public-domain basis: US public domain. Author died 1905 and the translator died 1893; the translation was
  published in 1873, long before the US public-domain cutoff. Project Gutenberg #103.
- Retrieved: 2026-12-11
- Rows taken: 79 (`pga-1.tsv` 69, `pga-5.tsv` 10)

### PG1661-doyle-sherlock

- Title: *The Adventures of Sherlock Holmes*, Arthur Conan Doyle (1892)
- URL: <https://www.gutenberg.org/cache/epub/1661/pg1661.txt> (Project Gutenberg eBook #1661)
- Publisher/author: Project Gutenberg; Sir Arthur Conan Doyle (1859-1930)
- License/public-domain basis: US public domain (published 1892; author died 1930). Project Gutenberg #1661.
- Retrieved: 2026-12-11
- Rows taken: 95 (`pga-2.tsv` 79, `pga-5.tsv` 16)

### PG2852-doyle-hound

- Title: *The Hound of the Baskervilles*, Arthur Conan Doyle (1902)
- URL: <https://www.gutenberg.org/cache/epub/2852/pg2852.txt> (Project Gutenberg eBook #2852)
- Publisher/author: Project Gutenberg; Sir Arthur Conan Doyle (1859-1930)
- License/public-domain basis: US public domain (published 1902; author died 1930). Project Gutenberg #2852.
- Retrieved: 2026-12-11
- Rows taken: 37 (`pga-3.tsv`)

### PG2097-doyle-sign4

- Title: *The Sign of the Four*, Arthur Conan Doyle (1890)
- URL: <https://www.gutenberg.org/cache/epub/2097/pg2097.txt> (Project Gutenberg eBook #2097)
- Publisher/author: Project Gutenberg; Sir Arthur Conan Doyle (1859-1930)
- License/public-domain basis: US public domain (published 1890; author died 1930). Project Gutenberg #2097.
- Retrieved: 2026-12-11
- Rows taken: 29 (`pga-4.tsv`)

Total rows: 240 (all `real-labeled`).

## Project Gutenberg books: Twain and Franklin

the author's own text was used; the Project Gutenberg header, footer, license text, and the editors' front matter,
chronology and notes were not copied. Sentences are verbatim (some trimmed to a clause; markup such as `_italic_`
underscores and `{footnote [...]}` wrappers removed; `1{three-quarters}` written as `1¾`). Locations in the `source`
column are chapter numbers (Life on the Mississippi) or line numbers in the downloaded `pg<id>.txt` file.

### PG148-franklin

- **Title**: The Autobiography of Benjamin Franklin
- **URL**: <https://www.gutenberg.org/cache/epub/148/pg148.txt> (Project Gutenberg eBook #148)
- **Author / publisher**: Benjamin Franklin (1706-1790); distributed by Project Gutenberg
- **License basis**: US public domain (author died 1790; text first published in the 1700s and 1800s)
- **Retrieved**: 2026-12-11
- **Rows taken**: 57 (`pgb-1.tsv`)

### PG245-twain-mississippi

- **Title**: Life on the Mississippi
- **URL**: <https://www.gutenberg.org/cache/epub/245/pg245.txt> (Project Gutenberg eBook #245)
- **Author / publisher**: Mark Twain (Samuel L. Clemens, 1835-1910); distributed by Project Gutenberg
- **License basis**: US public domain (author died 1910; first published 1883)
- **Retrieved**: 2026-12-11
- **Rows taken**: 113 (`pgb-2.tsv`)

### PG3177-twain-roughing-it

- **Title**: Roughing It
- **URL**: <https://www.gutenberg.org/cache/epub/3177/pg3177.txt> (Project Gutenberg eBook #3177)
- **Author / publisher**: Mark Twain (Samuel L. Clemens, 1835-1910); distributed by Project Gutenberg
- **License basis**: US public domain (author died 1910; first published 1872)
- **Retrieved**: 2026-12-11
- **Rows taken**: 98 (`pgb-3.tsv`)

Total rows: 268, all `real-labeled`.

## Project Gutenberg books: cookbook, Thoreau and Dana

All three texts were downloaded with `Invoke-WebRequest` from `https://www.gutenberg.org/cache/epub/<id>/pg<id>.txt`
into a local working folder; the Project Gutenberg header, footer, license and catalog boilerplate of each file was
excluded. Sentences were trimmed to short clauses where noted in the part files; markup residue (`_italics_`, `=bold=`,
`C_{6}H_{12}O_{6}` subscripts) was flattened. Curly quotes and apostrophes in the source were kept.

### PG65061-boston-cookbook

- **Title**: The Boston Cooking-School Cook Book
- **URL**: <https://www.gutenberg.org/ebooks/65061> (text: <https://www.gutenberg.org/cache/epub/65061/pg65061.txt>)
- **Author/publisher**: Fannie Merritt Farmer, 1910 edition (Little, Brown and Company); Project Gutenberg
- **Basis**: Project Gutenberg #65061, US public domain (author died 1915; published 1910)
- **Retrieved**: 2026-12-11
- **Rows taken**: 106 (`pgc-1.tsv`); source locations are chapter-level and approximate
- **Note**: the brief named PG 65, but ebook #65 is "The First 100,000 Prime Numbers"; the cookbook is #65061.

### PG205-walden

- **Title**: Walden, and On the Duty of Civil Disobedience
- **URL**: <https://www.gutenberg.org/ebooks/205> (text: <https://www.gutenberg.org/cache/epub/205/pg205.txt>)
- **Author/publisher**: Henry David Thoreau; Project Gutenberg
- **Basis**: Project Gutenberg #205, US public domain (author died 1862)
- **Retrieved**: 2026-12-11
- **Rows taken**: 37 (`pgc-2.tsv`)

### PG2055-two-years-before-the-mast

- **Title**: Two Years Before the Mast
- **URL**: <https://www.gutenberg.org/ebooks/2055> (text: <https://www.gutenberg.org/cache/epub/2055/pg2055.txt>)
- **Author/publisher**: Richard Henry Dana, Jr.; Project Gutenberg (includes a 1911-era editorial introduction)
- **Basis**: Project Gutenberg #2055, US public domain (author died 1882; first published 1840)
- **Retrieved**: 2026-12-11
- **Rows taken**: 51 (`pgc-3.tsv`); source locations are line numbers in the downloaded `pg2055.txt`

## This repository's documentation (MIT)

All sources are documents of this repository (DemaConsulting.Speech), license "MIT, this repository", retrieved
2026-12-11 from the worktree `C:\work\DemaConsulting\Libraries\Speech-examples` (branch
`feature/normalization-examples`). Rows per source id are counted over both part files. Nothing from
`data/normalization-examples/` was used.

| Source id | Repo path (MIT) | Rows |
| --- | --- | ---: |
| REPO-README | README.md | 15 |
| REPO-CONTRIBUTING | CONTRIBUTING.md | 18 |
| REPO-SECURITY | SECURITY.md | 5 |
| REPO-tech-accuracy | docs/technical_overview/accuracy-and-evaluation.md | 13 |
| REPO-tech-frontend | docs/technical_overview/english-front-end.md | 12 |
| REPO-tech-listening | docs/technical_overview/listening-loop.md | 8 |
| REPO-tech-licensing | docs/technical_overview/licensing-and-provenance.md | 12 |
| REPO-ug-installation | docs/user_guide/installation.md | 7 |
| REPO-ug-speech-cli | docs/user_guide/speech-cli.md | 10 |
| REPO-ug-text-analysis | docs/user_guide/text-analysis.md | 16 |
| REPO-ug-recognizing | docs/user_guide/recognizing-speech.md | 3 |
| REPO-ug-synthesizing | docs/user_guide/synthesizing-speech.md | 9 |
| REPO-ug-usage | docs/user_guide/usage.md | 2 |
| REPO-cli-readme | src/DemaConsulting.Speech.Cli/README.md | 6 |
| REPO-eval-nemotron | docs/evaluation/nemotron-stt/README.md | 12 |
| REPO-eval-phonemes-summary | docs/evaluation/phonemes-en/summary.md | 5 |
| REPO-eval-kokoro-adoption | docs/evaluation/phonemes-en/kokoro-adoption.md | 4 |
| REPO-eval-phonemes-oov | docs/evaluation/phonemes-en/oov.md | 6 |
| REPO-eval-text-en-external | docs/evaluation/text-en/external/README.md | 2 |
| REPO-data-phonemes-en | data/phonemes-en/README.md | 5 |
| REPO-data-listening | data/listening/README.md | 5 |
| REPO-tool-proofreader | tools/DemaConsulting.Speech.Proofreader/README.md | 4 |
| REPO-tool-sttevaluation | tools/DemaConsulting.Speech.SttEvaluation/README.md | 2 |
| REPO-tool-trainer | tools/DemaConsulting.Speech.Text.En.Trainer/README.md | 3 |
| REPO-tool-phonemes-tools | tools/DemaConsulting.Speech.Phonemes.En.Tools/README.md | 2 |
| REPO-tool-modelbundler | tools/ModelBundler/README.md | 9 |
| REPO-design-audio-file-reader | docs/design/speech/audio-subsystem/audio-file-reader.md | 2 |
| REPO-design-pre-roll | docs/design/speech/audio-subsystem/pre-roll-audio-capture-device.md | 1 |
| REPO-design-wav-decoder | docs/design/speech/audio-subsystem/wav-decoder.md | 1 |
| REPO-design-recognition-session | docs/design/speech/recognition-subsystem/recognition-session.md | 1 |
| REPO-design-layer2-rendering | docs/design/speech/synthesis-subsystem/layer2-rendering.md | 1 |
| REPO-design-sentence-chunker | docs/design/speech/synthesis-subsystem/sentence-chunker.md | 1 |
| REPO-design-recognition-panel | docs/design/speech-demo/recognition-panel-subsystem.md | 1 |
| REPO-design-devices-test-command | docs/design/speech-cli/device-commands-subsystem/devices-test-command.md | 2 |
| REPO-design-speech-cli-context | docs/design/speech-cli/context.md | 1 |
| REPO-design-http-download-client | docs/design/speech/model-management-subsystem/http-model-download-client.md | 1 |
| REPO-design-download-mirror | docs/design/speech/model-management-subsystem/download-mirror.md | 1 |
| REPO-design-reference-voice-pack | docs/design/speech/model-management-subsystem/reference-voice-pack.md | 1 |
| REPO-design-part-of-speech | docs/design/ots/part-of-speech.md | 1 |
| REPO-verif-chatterbox | docs/verification/speech-onnx-chatterboxturbo/ (two documents) | 3 |
| REPO-verif-nemotron | docs/verification/speech-onnx-nemotron-stt/recognition-subsystem.md | 1 |
| REPO-verif-lowpass-filter | docs/verification/speech/audio-subsystem/windowed-sinc-lowpass-filter.md | 1 |
| REPO-verif-piper | docs/verification/speech-onnx-piper/ (two documents) | 2 |
| REPO-reqstream-platform | docs/reqstream/speech/platform-requirements.yaml (a requirement title) | 1 |
| REPO-reqstream-ots | docs/reqstream/ots/ (two requirement titles) | 2 |
| REPO-github-standards | .github/standards/ (three standards) | 5 |
| REPO-github-agents | .github/agents/software-architect.agent.md | 1 |

Total rows: 225 (all `real-labeled`).

## Model-authored: software engineering prose

### AI-software

- **id**: AI-software
- **title**: AI coding assistant style technical prose (status reports, PR descriptions, commit messages, code review
  comments, debugging explanations, test results, CI log summaries, release notes)
- **publisher / author**: written by the GitHub Copilot agent for this repository
- **license / basis**: authored for this repository (model-authored); no third-party text; all names, numbers, paths and
  URLs are invented examples (example.com / example.org domains)
- **retrieval date**: 2026-12-11
- **rows taken**: 137 (70 in aisw-1.tsv, 67 in aisw-2.tsv); source column locations: test-results, ci-log,
  status-report, pr-description, commit-message, code-review, debugging, release-notes

## Model-authored: data, operations and everyday prose

### AI-general

- **Title**: AI-style technical prose on data, ML, operations, cost, science, health, travel and everyday topics
- **Publisher / author**: authored for this repository (model-authored)
- **License / basis**: original sentences written for this repository by the project (model-authored); no third-party
  text copied
- **Retrieval date**: 2026-12-11
- **Rows taken**: 152 (aigen-1: 53 ML/benchmark, aigen-2: 43 cost/ops, aigen-3: 56 science/health/travel/everyday)
