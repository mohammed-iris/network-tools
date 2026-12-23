#!/bin/sh
# Builds and runs the tests with Mono (Linux, CI).
set -e
cd "$(dirname "$0")/.."
out=$(mktemp -d)
refs="-r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Management.dll"
mcs -langversion:5 -nowarn:0067,0219,0169,0649 -d:DHCP $refs -main:Tests -out:"$out/dhcp.exe" tests/Tests.cs MyDHCP/src/*.cs
mcs -langversion:5 -nowarn:0067,0219,0169,0649 $refs -main:Tests -out:"$out/mcast.exe" tests/Tests.cs McastScope/src/*.cs
code=0
echo MyDHCP; mono "$out/dhcp.exe" || code=1
echo McastScope; mono "$out/mcast.exe" || code=1
exit $code
