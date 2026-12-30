# Dependency notices

The [MIT license](LICENSE) covers original Kvitton source. Dependencies retain their own licenses. This repository ships source and synthetic fixtures, without prebuilt application bundles or external services.

## PDF export

Kvitton calls QuestPDF from [the report writer](backend/src/Kvitton.Application/Export/ReceiptPeriodReportPdfWriter.cs) and selects `LicenseType.Community`. The library is governed by [QuestPDF's Community License](https://www.questpdf.com/license/community.html). Review the [license selection guide](https://www.questpdf.com/license/) for your use case. Selecting an enum does not establish eligibility. If required, obtain the appropriate license and update the configuration before use.

## Maps

The map displays OpenStreetMap attribution. Preserve it and review the [data license](https://www.openstreetmap.org/copyright) and [tile usage policy](https://operations.osmfoundation.org/policies/tiles/). Opening a map can contact an external tile service. Geocoding is turned off in the sample configuration. Review the [Nominatim policy](https://operations.osmfoundation.org/policies/nominatim/) and configure your own identifying user agent before opting in.

## Other dependencies

The versioned [frontend lockfile](frontend/package-lock.json) and .NET project files identify packages. Preserve applicable notices for fonts, icons, JavaScript and native image libraries in redistributed builds. Review resolved dependencies with `dotnet list Kvitton.sln package --include-transitive` and `npm ls --all` in the frontend directory.

The optional DocumentAI service runs separately and has its [own dependency notices](https://github.com/aedin-bashar/DocumentAI-public/blob/main/THIRD-PARTY.md).
