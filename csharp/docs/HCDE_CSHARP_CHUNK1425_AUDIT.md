# Chunk 1425 reverb editor fields and export

Port commit `e4ff9474f62027844c92ac9e8b78ccfd41df864c`.

The port covers 219 native lines across ten complete functions in
`src/common/audio/sound/s_reverbedit.cpp`, with 161 managed lines.

Field actions read and clamp values through the existing reverb field
catalog. Menu adapters receive typed selection and save rows. Save
selection tracks custom entries in registry order and exports the chosen
environments relative to their inheritance presets.

The port checks save indexes with a strict upper bound. Export validates
preset indexes before opening the destination, uses shifted masks for
Boolean values, and preserves the sign of negative fractional values.
Writer creation and menu item construction use host callbacks. The
tests exercise the managed writer and menu callbacks. Live VM and
filesystem integration remain outside the tested scope.

Both focused tests passed with a warnings-as-errors solution build.
Coverage passed on the port commit and strict re-audit reported zero hard
failures and zero soft warnings.

## Follow-up audit

Reviewed the ten native functions against the managed editor and writer.
Saving with unchecked rows previously opened the destination and could
truncate an existing file. The command now clears its selection state
without opening a writer when no environment is selected. A regression
test verifies that the destination callback is skipped.

All 14 solution test projects passed with zero failures.
