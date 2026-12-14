# Changelog

All notable changes to QuickFind are documented in this file.

The format is based on Keep a Changelog, and this project adheres to Semantic Versioning.

## [1.0.1] - 2026-12-15
Stable search state, non-flickering preview, and idle tab guard fixes.

### Fixed
- Guarded search execution and index status updates behind active search or filter criteria so category tabs and result lists stay idle until a search query or filter is chosen.
- Prevented repeated search refreshes, scroll resets, and preview panel flickering when scrolling or selecting items while background watcher updates run.
- Updated result list scroll reset handling when query or filter criteria change.
