"""Gates a conformance run on expected_failures.txt.

Usage: python check_results.py <runner output log> [expected_failures.txt]
Exits non-zero when a test fails that is not listed, or a listed test no longer fails.
"""

import pathlib
import re
import sys

here = pathlib.Path(__file__).parent
log = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8", errors="replace")

expected = {
    line.strip()
    for line in (pathlib.Path(sys.argv[2]) if len(sys.argv) > 2 else here / "expected_failures.txt").read_text(encoding="utf-8").splitlines()
    if line.strip() and not line.startswith("#")
}
# Python 3.11 prints `test (module.Class)`; 3.12 and later print `test (module.Class.test)`.
failed = {
    case if case.endswith(f".{test}") else f"{case}.{test}"
    for test, case in re.findall(r"^(?:FAIL|ERROR): (\w+) \(([\w.]+)\)", log, re.MULTILINE)
}

if "CONFORMANCE TEST SUMMARY" not in log:
    sys.exit("The conformance run did not finish; see the log above.")

unexpected = sorted(failed - expected)
fixed = sorted(expected - failed)
for test in unexpected:
    print(f"::error title=Conformance failure::{test}")
for test in fixed:
    print(f"::error title=Conformance test now passes::{test}: remove it from expected_failures.txt")

print(f"{len(failed)} failed, {len(failed & expected)} of them expected.")
sys.exit(1 if unexpected or fixed else 0)
