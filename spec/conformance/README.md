# Todomark conformance fixtures

This folder holds small test files written from SPEC.md (draft 0.1) alone, as an independent reading.
Each case is a pair: `<name>.todomark` (the input, LF line endings, no BOM) and `<name>.json` (the expected reading).
The JSON has the shape of the "Data model" section: `header`, `lines`, `tasks`; every task field is present, line numbers start at 1.
Cases are grouped by conformance level: `level0` (lines, header, boxes, children, block), `level1` (markers, twins, ids, links), `level2` (planning tags, closed tasks, views and settings).
A tool reads each `.todomark` file with its parser, serializes the result in the data model shape, and compares it to the `.json` (as JSON values, key order ignored).
A tool passes a level when it matches every case of that level and of the levels below it.
Each case checks one rule, named in kebab-case; where the spec could be read two ways, the file records one reading (see the review notes).
A mismatch means the tool, the spec or the fixture is wrong: decide which, and fix it.
Fixtures that only the reference implementation passes are not conformance tests: add a case only when the spec text supports the expected result.
