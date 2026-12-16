// A hung test fails under its own name after this long, and the run goes on (#100). The slowest test takes
// a few seconds; the CI job stops at 15 minutes, too late and without a word on which test hung.
[assembly: Timeout(120_000)]
