# Changelog

## [0.6.1](https://github.com/Atypical-Consulting/Isotope/compare/v0.6.0...v0.6.1) (2026-12-26)


### Dependencies

* Update dependency TUnit to 1.95.10 ([#131](https://github.com/Atypical-Consulting/Isotope/issues/131)) ([0de11ed](https://github.com/Atypical-Consulting/Isotope/commit/0de11edf0072f87bd4bedb722d0be6e72ea6fc63))

## [0.6.0](https://github.com/Atypical-Consulting/Isotope/compare/v0.5.0...v0.6.0) (2026-12-22)


### Added

* target net10.0 too, and align the packages with the portfolio ADRs ([#129](https://github.com/Atypical-Consulting/Isotope/issues/129)) ([4604686](https://github.com/Atypical-Consulting/Isotope/commit/4604686c8fe7c71a6df83ff76d8e2da4107730be))


### Dependencies

* Update non-major dependencies ([#127](https://github.com/Atypical-Consulting/Isotope/issues/127)) ([ed786c9](https://github.com/Atypical-Consulting/Isotope/commit/ed786c97307c13386f2129f1ab55e7df1ef03c7f))
* Update non-major dependencies ([#130](https://github.com/Atypical-Consulting/Isotope/issues/130)) ([567ae2d](https://github.com/Atypical-Consulting/Isotope/commit/567ae2d7f662f0763fd9199656fd38a65bb9325c))

## [0.5.0](https://github.com/Atypical-Consulting/Isotope/compare/v0.4.0...v0.5.0) (2026-12-17)


### Added

* **cli:** options from unprefixed environment variables, ignoring case and underscores, and Flag() ([#120](https://github.com/Atypical-Consulting/Isotope/issues/120)) ([#125](https://github.com/Atypical-Consulting/Isotope/issues/125)) ([ac00900](https://github.com/Atypical-Consulting/Isotope/commit/ac00900b274035a12511fafb9294c175df1de46b))
* **core:** targets that return Task or void, and a thrown failure reported as its Step ([#119](https://github.com/Atypical-Consulting/Isotope/issues/119)) ([#122](https://github.com/Atypical-Consulting/Isotope/issues/122)) ([6a68ebe](https://github.com/Atypical-Consulting/Isotope/commit/6a68ebe563b4505d191523e9b9a2e05e05ea25d3))
* **process:** Sh.Capture for stdout lines, and Sh.Run echoes the command it starts ([#121](https://github.com/Atypical-Consulting/Isotope/issues/121)) ([#126](https://github.com/Atypical-Consulting/Isotope/issues/126)) ([4f03c47](https://github.com/Atypical-Consulting/Isotope/commit/4f03c477e63bd1cdee30e6bfb543fcdc91e3a29a))


### Dependencies

* Update dependency TUnit to 1.92.1 ([#124](https://github.com/Atypical-Consulting/Isotope/issues/124)) ([6d29036](https://github.com/Atypical-Consulting/Isotope/commit/6d29036a13820b3da62738a993fcba48adb503b6))

## [0.4.0](https://github.com/Atypical-Consulting/Isotope/compare/v0.3.1...v0.4.0) (2026-12-16)


### Added

* **cli:** --skip targets, and target names as written in C# ([#112](https://github.com/Atypical-Consulting/Isotope/issues/112)) ([#117](https://github.com/Atypical-Consulting/Isotope/issues/117)) ([b0679c1](https://github.com/Atypical-Consulting/Isotope/commit/b0679c100dfe8e391833ecaae84c8510ba71afd6))
* **core:** order a target after another without depending on it ([#111](https://github.com/Atypical-Consulting/Isotope/issues/111)) ([#115](https://github.com/Atypical-Consulting/Isotope/issues/115)) ([2e2ec4c](https://github.com/Atypical-Consulting/Isotope/commit/2e2ec4cc06f588cd9eb8f40a5238322a922e5fcf))
* **process:** give a tool environment variables, and its stderr a writer of its own ([#110](https://github.com/Atypical-Consulting/Isotope/issues/110)) ([#114](https://github.com/Atypical-Consulting/Isotope/issues/114)) ([317992b](https://github.com/Atypical-Consulting/Isotope/commit/317992bb3ea45acf1682413e3746e78545769d8c))


### Dependencies

* Update non-major dependencies ([#106](https://github.com/Atypical-Consulting/Isotope/issues/106)) ([5dc7b8e](https://github.com/Atypical-Consulting/Isotope/commit/5dc7b8eef230d22fd0ecf5c792fe7858483f5154))

## [0.3.1](https://github.com/Atypical-Consulting/Isotope/compare/v0.3.0...v0.3.1) (2026-12-12)


### Fixed

* **cli:** answer --help with the target list ([#103](https://github.com/Atypical-Consulting/Isotope/issues/103)) ([d6bdc6a](https://github.com/Atypical-Consulting/Isotope/commit/d6bdc6a58e709c905f77580650ec01ca9212e004))


### Changed

* follow the default branch to dev (ADR 0012) ([#108](https://github.com/Atypical-Consulting/Isotope/issues/108)) ([a21cc03](https://github.com/Atypical-Consulting/Isotope/commit/a21cc03f603b0c33e287fd509314069e38543120))


### Dependencies

* Update dependency TUnit to 1.90.2 ([#105](https://github.com/Atypical-Consulting/Isotope/issues/105)) ([1453aa2](https://github.com/Atypical-Consulting/Isotope/commit/1453aa2e1d81788436aa024a2001109d58c7baea))

## [0.3.0](https://github.com/Atypical-Consulting/Isotope/compare/v0.2.0...v0.3.0) (2026-12-02)


### ⚠ BREAKING CHANGES

* **process:** on Windows, a relative path to a .cmd or .bat means the current folder, never workingDirectory. Such a script is refused when the current folder's name holds ^ % !. A script named in full is refused in a folder that starts with \\, as npm already was.
* **process:** on Windows, a .cmd or .bat in the current folder needs a folder part: write ./gradlew.bat, not gradlew.bat.

### Added

* **cli:** annotate failed targets on GitHub Actions ([#46](https://github.com/Atypical-Consulting/Isotope/issues/46)) ([#91](https://github.com/Atypical-Consulting/Isotope/issues/91)) ([86e9354](https://github.com/Atypical-Consulting/Isotope/commit/86e93548dd825aab5c4e0a0c9f2d85d492574292))
* **core:** accept synchronous target work ([#75](https://github.com/Atypical-Consulting/Isotope/issues/75)) ([#95](https://github.com/Atypical-Consulting/Isotope/issues/95)) ([ebabd7c](https://github.com/Atypical-Consulting/Isotope/commit/ebabd7c80818d5bc19f8488912d8fdc7954d894f))
* **core:** report build class mistakes as compile errors ([#82](https://github.com/Atypical-Consulting/Isotope/issues/82)) ([#89](https://github.com/Atypical-Consulting/Isotope/issues/89)) ([324fdaa](https://github.com/Atypical-Consulting/Isotope/commit/324fdaac79e84c62cf94b0a62e11a16f33a98e16))
* **core:** write builds as a class ([#81](https://github.com/Atypical-Consulting/Isotope/issues/81)) ([#86](https://github.com/Atypical-Consulting/Isotope/issues/86)) ([6cbb8ef](https://github.com/Atypical-Consulting/Isotope/commit/6cbb8ef155706a09d50c9ee46e789d7c854ad2eb))
* **dotnet:** add Isotope.DotNet, six dotnet commands ([#83](https://github.com/Atypical-Consulting/Isotope/issues/83)) ([#90](https://github.com/Atypical-Consulting/Isotope/issues/90)) ([b90a353](https://github.com/Atypical-Consulting/Isotope/commit/b90a35335d6422396c94dae526485e64155b67ea))
* **mcp:** serve a build class and build Isotope with one ([#84](https://github.com/Atypical-Consulting/Isotope/issues/84)) ([#92](https://github.com/Atypical-Consulting/Isotope/issues/92)) ([8459469](https://github.com/Atypical-Consulting/Isotope/commit/84594696fd902f1accd19913a9a7ec3ec2771997))
* **process:** start .cmd tools by bare name on Windows, safely ([#43](https://github.com/Atypical-Consulting/Isotope/issues/43)) ([#94](https://github.com/Atypical-Consulting/Isotope/issues/94)) ([9a269c4](https://github.com/Atypical-Consulting/Isotope/commit/9a269c4f52cd00ad2426600d0af4b154df816231))


### Fixed

* **cli:** obey a tool's GitHub orders once ([#93](https://github.com/Atypical-Consulting/Isotope/issues/93)) ([#96](https://github.com/Atypical-Consulting/Isotope/issues/96)) ([ac9a255](https://github.com/Atypical-Consulting/Isotope/commit/ac9a25503852dd7d3de6d4f519ecd82d504f0a76))
* **process:** run the npm.cmd on PATH, never a copy in the current folder ([#97](https://github.com/Atypical-Consulting/Isotope/issues/97)) ([#98](https://github.com/Atypical-Consulting/Isotope/issues/98)) ([3ac8f9a](https://github.com/Atypical-Consulting/Isotope/commit/3ac8f9a62b523fdfd696de935b3e2f66208a9841))
* **process:** run the script a relative path means, never a copy in workingDirectory ([#99](https://github.com/Atypical-Consulting/Isotope/issues/99)) ([#102](https://github.com/Atypical-Consulting/Isotope/issues/102)) ([da888df](https://github.com/Atypical-Consulting/Isotope/commit/da888df5b2de6c90b6dcffea5b464b47d498082b))


### Changed

* keep the docs package pins in step with each release ([#72](https://github.com/Atypical-Consulting/Isotope/issues/72)) ([#87](https://github.com/Atypical-Consulting/Isotope/issues/87)) ([f8c27fa](https://github.com/Atypical-Consulting/Isotope/commit/f8c27faed200f36159b40d3b716808d5e524f81c))
* stop a CI job that runs longer than 15 minutes ([#100](https://github.com/Atypical-Consulting/Isotope/issues/100)) ([#101](https://github.com/Atypical-Consulting/Isotope/issues/101)) ([1da6c3e](https://github.com/Atypical-Consulting/Isotope/commit/1da6c3eb8fb7fa7fba0db73ad8cc4696efb063c3))


### Documentation

* pin the docs to Isotope 0.2.0 ([#72](https://github.com/Atypical-Consulting/Isotope/issues/72)) ([#78](https://github.com/Atypical-Consulting/Isotope/issues/78)) ([0bc8a2e](https://github.com/Atypical-Consulting/Isotope/commit/0bc8a2ec484279ab5206aff1d380dad7c7eeebaf))
* say what the .NET 11 SDK requirement means for older projects ([#76](https://github.com/Atypical-Consulting/Isotope/issues/76)) ([#88](https://github.com/Atypical-Consulting/Isotope/issues/88)) ([cde9aa0](https://github.com/Atypical-Consulting/Isotope/commit/cde9aa02705dea9906d5a63dc05862295568885c))

## [0.2.0](https://github.com/Atypical-Consulting/Isotope/compare/v0.1.0...v0.2.0) (2026-12-02)


### ⚠ BREAKING CHANGES

* **core:** Step and TargetOutcome gain the case CheckFailed. A switch over either union without a discard arm must handle it (CS8509).

### Added

* **cli:** add Params.Require for required options ([#74](https://github.com/Atypical-Consulting/Isotope/issues/74)) ([#77](https://github.com/Atypical-Consulting/Isotope/issues/77)) ([662ed6e](https://github.com/Atypical-Consulting/Isotope/commit/662ed6ea2152e61ab0471d801843d9c2bc367606))
* **core:** add CheckFailed for a failed check that is not a tool ([#70](https://github.com/Atypical-Consulting/Isotope/issues/70)) ([#73](https://github.com/Atypical-Consulting/Isotope/issues/73)) ([02b4a8b](https://github.com/Atypical-Consulting/Isotope/commit/02b4a8b3c60cfe73788590d77748f0bbf1d952f6))


### Documentation

* install Isotope from NuGet in getting started and the docs ([#26](https://github.com/Atypical-Consulting/Isotope/issues/26)) ([#69](https://github.com/Atypical-Consulting/Isotope/issues/69)) ([792e1c9](https://github.com/Atypical-Consulting/Isotope/commit/792e1c96c533bb29d75c2a59da3e3bd0c2840357))

## 0.1.0 (2026-11-30)


### ⚠ BREAKING CHANGES

* **core:** make target dependencies immutable, so no cycle can be built ([#8](https://github.com/Atypical-Consulting/Isotope/issues/8)) (#47)

### Added

* **ci:** Isotope builds itself with build.cs ([#27](https://github.com/Atypical-Consulting/Isotope/issues/27)) ([#33](https://github.com/Atypical-Consulting/Isotope/issues/33)) ([0f729a5](https://github.com/Atypical-Consulting/Isotope/commit/0f729a590780b7b6463901aed87d92d6b320373d))
* **cli:** Params, Reporter and Build.Run entry point ([#6](https://github.com/Atypical-Consulting/Isotope/issues/6)) ([#21](https://github.com/Atypical-Consulting/Isotope/issues/21)) ([f51931b](https://github.com/Atypical-Consulting/Isotope/commit/f51931b99539044ec59f3d623ff9072539ba6690))
* **cli:** print a failing tool's last lines under its FAIL line ([#34](https://github.com/Atypical-Consulting/Isotope/issues/34)) ([#44](https://github.com/Atypical-Consulting/Isotope/issues/44)) ([4d86c85](https://github.com/Atypical-Consulting/Isotope/commit/4d86c850e7688a639bb95bb75d6c1c9bb505642e))
* **core:** make target dependencies immutable, so no cycle can be built ([#8](https://github.com/Atypical-Consulting/Isotope/issues/8)) ([#47](https://github.com/Atypical-Consulting/Isotope/issues/47)) ([29b77d4](https://github.com/Atypical-Consulting/Isotope/commit/29b77d4d296fbcc00c12a2a1648b0babe8538f0e))
* **core:** report a cancelled action's OperationCanceledException as Cancelled ([#20](https://github.com/Atypical-Consulting/Isotope/issues/20)) ([#32](https://github.com/Atypical-Consulting/Isotope/issues/32)) ([3c19e77](https://github.com/Atypical-Consulting/Isotope/commit/3c19e77b7fc99573b99987795d9b07f30b3f817c))
* **core:** report an all-cancellation AggregateException as Cancelled ([#37](https://github.com/Atypical-Consulting/Isotope/issues/37)) ([#51](https://github.com/Atypical-Consulting/Isotope/issues/51)) ([04bd643](https://github.com/Atypical-Consulting/Isotope/commit/04bd6434741ff98b2d181b865308ffdcbf2d3549))
* **core:** run plan levels concurrently with outcomes as values ([#5](https://github.com/Atypical-Consulting/Isotope/issues/5)) ([#10](https://github.com/Atypical-Consulting/Isotope/issues/10)) ([eb74fef](https://github.com/Atypical-Consulting/Isotope/commit/eb74fef5774117ef3f280117e119885d84311dcb))
* **core:** target model, Step union and Planner ([#3](https://github.com/Atypical-Consulting/Isotope/issues/3)) ([#7](https://github.com/Atypical-Consulting/Isotope/issues/7)) ([a8d94c1](https://github.com/Atypical-Consulting/Isotope/commit/a8d94c1934754a6c61c1e7dab8faf3bd962900a4))
* **mcp:** release Isotope.Mcp and document agent use ([#59](https://github.com/Atypical-Consulting/Isotope/issues/59)) ([#68](https://github.com/Atypical-Consulting/Isotope/issues/68)) ([a56ed34](https://github.com/Atypical-Consulting/Isotope/commit/a56ed34d6ca122e0492dda52b8a9342bf84990ec))
* **mcp:** run targets with isotope_run and structured outcomes ([#58](https://github.com/Atypical-Consulting/Isotope/issues/58)) ([#67](https://github.com/Atypical-Consulting/Isotope/issues/67)) ([bdc69b8](https://github.com/Atypical-Consulting/Isotope/commit/bdc69b8c808a1aa87af8f9fd6963ed8146947fe3))
* **mcp:** serve isotope_targets and isotope_plan over MCP stdio ([#57](https://github.com/Atypical-Consulting/Isotope/issues/57)) ([#61](https://github.com/Atypical-Consulting/Isotope/issues/61)) ([9857a2c](https://github.com/Atypical-Consulting/Isotope/commit/9857a2ceeba6c2b990f68ccde40afe1ef65bd8b1))
* **process:** find extension-less tools on Windows through PATHEXT ([#35](https://github.com/Atypical-Consulting/Isotope/issues/35)) ([#40](https://github.com/Atypical-Consulting/Isotope/issues/40)) ([2f9f608](https://github.com/Atypical-Consulting/Isotope/commit/2f9f608d8f5299e71deb60b3e39105b546c18448))
* **process:** Sh.Run safe cross-platform process runner ([#4](https://github.com/Atypical-Consulting/Isotope/issues/4)) ([#9](https://github.com/Atypical-Consulting/Isotope/issues/9)) ([0a07c57](https://github.com/Atypical-Consulting/Isotope/commit/0a07c57ad08ccd000d31265bc718d34b0e5ec36c))


### Fixed

* **cli:** route usage errors to stderr and end options at a bare -- ([#23](https://github.com/Atypical-Consulting/Isotope/issues/23)) ([#31](https://github.com/Atypical-Consulting/Isotope/issues/31)) ([d30b551](https://github.com/Atypical-Consulting/Isotope/commit/d30b551c9d24510bf2e2b4029beba26dbf117156))
* **process:** return once the tool exits, even if a grandchild holds the output open ([#19](https://github.com/Atypical-Consulting/Isotope/issues/19)) ([#30](https://github.com/Atypical-Consulting/Isotope/issues/30)) ([64b7cd4](https://github.com/Atypical-Consulting/Isotope/commit/64b7cd4957b6d4bc4b8e00409dd11f58f920398e))


### Changed

* compile build.cs in its own timed step ([#36](https://github.com/Atypical-Consulting/Isotope/issues/36)) ([#42](https://github.com/Atypical-Consulting/Isotope/issues/42)) ([6497222](https://github.com/Atypical-Consulting/Isotope/commit/649722236a5d7f4175a49e11bcab5c73a5b42a1d))
* compile the C# snippets in README.md and docs/ ([#24](https://github.com/Atypical-Consulting/Isotope/issues/24)) ([#45](https://github.com/Atypical-Consulting/Isotope/issues/45)) ([10b5cf4](https://github.com/Atypical-Consulting/Isotope/commit/10b5cf4f31e1d8af6806e996ef78c4e15013a76a))
* publish releases to nuget.org with Trusted Publishing ([#25](https://github.com/Atypical-Consulting/Isotope/issues/25)) ([0a06a60](https://github.com/Atypical-Consulting/Isotope/commit/0a06a600c9d652df119f99f5d8ed4bb0235297c0))
* release with release-please and carry Renovate updates into releases ([#15](https://github.com/Atypical-Consulting/Isotope/issues/15)) ([cc2cbce](https://github.com/Atypical-Consulting/Isotope/commit/cc2cbceee864bfa8c51ba35510dfff0368762b9d))
* run Stryker mutation tests weekly ([#28](https://github.com/Atypical-Consulting/Isotope/issues/28)) ([#48](https://github.com/Atypical-Consulting/Isotope/issues/48)) ([8e60ce4](https://github.com/Atypical-Consulting/Isotope/commit/8e60ce4a8f609570e5f075f83e96f8509c58898e))
* start releases at 0.1.0 ([#18](https://github.com/Atypical-Consulting/Isotope/issues/18)) ([41cde3a](https://github.com/Atypical-Consulting/Isotope/commit/41cde3aa9e108541a4d2574edabe2c785203eb49))
* stop the AOT publish from re-restoring during the parallel test level ([#39](https://github.com/Atypical-Consulting/Isotope/issues/39)) ([#41](https://github.com/Atypical-Consulting/Isotope/issues/41)) ([12fd4b9](https://github.com/Atypical-Consulting/Isotope/commit/12fd4b97ccfc6aa3932c068d332deec310e24448))


### Documentation

* documentation website for GitHub Pages ([#22](https://github.com/Atypical-Consulting/Isotope/issues/22)) ([8dc1008](https://github.com/Atypical-Consulting/Isotope/commit/8dc1008bcfdbc6a9d2d287d3ce2ca43cd0b8411f))
* fix landing graph transparency and overlaps ([#50](https://github.com/Atypical-Consulting/Isotope/issues/50)) ([00a7439](https://github.com/Atypical-Consulting/Isotope/commit/00a7439b7bfea10734687a0ab49842b3c4f765a3))
* highlight code blocks on the docs site ([#65](https://github.com/Atypical-Consulting/Isotope/issues/65)) ([da80757](https://github.com/Atypical-Consulting/Isotope/commit/da807576ce50f940337b234c5afd2b1a312baf99))
* name the AggregateException cancellation case in CLAUDE.md ([#52](https://github.com/Atypical-Consulting/Isotope/issues/52)) ([#55](https://github.com/Atypical-Consulting/Isotope/issues/55)) ([e708b31](https://github.com/Atypical-Consulting/Isotope/commit/e708b31218337d8d60577ca2989e8f7985b61f7e))
* Open Graph, structured data and sitemap for the docs site ([#54](https://github.com/Atypical-Consulting/Isotope/issues/54)) ([66eb0e3](https://github.com/Atypical-Consulting/Isotope/commit/66eb0e313242fa837a784455d5d6e2f8139574a5))
* publish llms.txt and Markdown companions of the docs pages ([#56](https://github.com/Atypical-Consulting/Isotope/issues/56)) ([#60](https://github.com/Atypical-Consulting/Isotope/issues/60)) ([27a30c9](https://github.com/Atypical-Consulting/Isotope/commit/27a30c931917d65f366bd3a66afcdded054591f6))
* require documentation to ship with every feature ([#14](https://github.com/Atypical-Consulting/Isotope/issues/14)) ([b3348e8](https://github.com/Atypical-Consulting/Isotope/commit/b3348e88672e5ccc773904521d4c2075fc25346b))
* use the social preview card as the README banner ([#53](https://github.com/Atypical-Consulting/Isotope/issues/53)) ([a3943a4](https://github.com/Atypical-Consulting/Isotope/commit/a3943a4175590cd81ef712402b3d1b9fa813d948))


### Dependencies

* Update actions/checkout action to v7 ([#11](https://github.com/Atypical-Consulting/Isotope/issues/11)) ([072ccc8](https://github.com/Atypical-Consulting/Isotope/commit/072ccc871f0356a711cd25b2e7154473630e6934))
* Update actions/setup-dotnet action to v6 ([#12](https://github.com/Atypical-Consulting/Isotope/issues/12)) ([0cbac1c](https://github.com/Atypical-Consulting/Isotope/commit/0cbac1c3da85eb51c2c95f083319d132bee19c02))
* Update actions/upload-artifact action to v7 ([#16](https://github.com/Atypical-Consulting/Isotope/issues/16)) ([a639923](https://github.com/Atypical-Consulting/Isotope/commit/a639923c2243e0de3c220cb9d86b1b1dfb4934ca))
