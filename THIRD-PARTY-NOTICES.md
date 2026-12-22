# Third-party notices

Parking Tracker uses the data below. The car models of the My vehicle form come from the Dutch vehicle register
([ADR-0048](docs/adr/0048-pick-the-car-model-from-the-rdw-register.md)). The rest of the vehicle catalogue is designed
in [ADR-0042](docs/adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md) and is not built
yet; the sections after the first are the draft of the credit it owes.

## Dutch vehicle register (RDW)

- Data: the open data of the Rijksdienst voor het Wegverkeer (RDW), dataset "Gekentekende voertuigen"
  (`m9d7-ebf2`) on [opendata.rdw.nl](https://opendata.rdw.nl/). The job reads one aggregate of the passenger cars: the
  make, the commercial name, the number of cars and the first and last date of admission.
- Licence: Public Domain, as the RDW states for its open data. No credit is required.
- Changes: the names are grouped by make and model, the spellings of one model are merged, and the models of the
  curated makes are published with the first and last year; the number of cars only orders the list.
- Credit, given as a courtesy in the My vehicle form and here: "Team Open Data RDW".

## European Environment Agency (EEA)

- Data: monitoring of CO2 emissions from new passenger cars, Regulation (EU) 2019/631.
- Licence: CC BY 4.0, as published in the [EEA legal notice](https://www.eea.europa.eu/en/legal-notice). The dataset's
  own catalogue record is not checked yet; the EEA services were down on 2026-12-06.
- Changes: the registrations are aggregated and normalised into a catalogue of makes, models and variants.
- Attribution wording, to confirm: "Vehicle data: European Environment Agency (EEA), Monitoring of CO2 emissions from
  passenger cars, CC BY 4.0; aggregated and normalised by Parking Tracker."

## Open EV Data

- Data: electric vehicle specifications (battery, AC and DC charging) from
  [Open EV Data](https://github.com/KilowattApp/open-ev-data), pinned to commit
  `32d7dc59e7b8b7391572ca1e132a1517be9a3b5e` (2025-04-12). The repository is archived.
- Licence: MIT License with Attribution Requirement. Copyright (c) 2024 Tijs Teulings.
- Attribution, as the licence requires: `Open EV Data (https://github.com/KilowattApp/open-ev-data)`.

The licence text at the pinned commit:

```text
MIT License with Attribution Requirement

Copyright (c) 2024 Tijs Teulings

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

1. The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

2. Attribution Requirement: Any use of the Software in a product, application,
website, or other public-facing implementation must include clear and visible
attribution to "Open EV Data (https://github.com/KilowattApp/open-ev-data)"
in one of the following locations:
   - About page or section
   - Documentation
   - README file
   - Other appropriate location where credits are typically displayed

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
