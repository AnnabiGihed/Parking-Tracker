# Third-party notices

Parking Tracker uses the data below. The vehicle catalogue is designed in
[ADR-0042](docs/adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md) and is not built
yet; this page is the draft of the credit it owes.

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
