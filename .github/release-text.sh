#!/usr/bin/env bash
# Writes the text of a release, or fails when the tag does not fit to the project. It changes nothing.
#   bash .github/release-text.sh v0.1.0
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."
tag=${1:?Which tag?}
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
if [ "$tag" != "v$version" ]; then
  echo "The tag is $tag, but the version in Directory.Build.props is $version." >&2
  exit 1
fi
news=$(awk -v heading="## $version" '/^## / { found = ($0 == heading); next } found' CHANGELOG.md)
if [ -z "${news//[[:space:]]/}" ]; then
  echo "CHANGELOG.md says nothing about $version." >&2
  exit 1
fi
cat <<END
$news

## Which file

- **\`FamilyLinkWindows-$version-installer.exe\`** is for everybody. Start it from your own Windows account, and not from the one of your child. It also updates an older version, and keeps everything that is set up.
- \`FamilyLinkWindows-$version-win-x64.zip\` is for using the program in a terminal, without the installer. It needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

Both need 64-bit Windows 10 (version 2004) or newer, with Microsoft Edge or Google Chrome.

**Windows warns about both**, as they are not signed. When your browser holds the file back, choose to keep it. When Windows says that it has protected your PC, choose "More info" and then "Run anyway".

[How to set it up](https://github.com/ofzza/FamilyLinkWindows/blob/$tag/README.md#usage)

This is an unofficial and experimental project. It is not affiliated with Google, and can stop working when Google changes something.
END
