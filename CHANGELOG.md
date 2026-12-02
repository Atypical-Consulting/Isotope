# Changelog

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
