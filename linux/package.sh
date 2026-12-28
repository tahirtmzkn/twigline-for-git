#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Twigline.Linux.csproj)
out=bin/package
root=$out/root/usr
deb=twigline_${version}_amd64.deb

rm -rf "$out"
mkdir -p "$root"/{bin,lib/twigline,share/applications,share/icons/hicolor/256x256/apps,share/doc/twigline} "$out/control"
"${DOTNET:-dotnet}" publish Twigline.Linux.csproj -c Release -r linux-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o "$out/publish" -v q

cp "$out/publish/twigline" "$root/lib/twigline/twigline"
tr -d '\r' < ../LICENSE > "$root/share/doc/twigline/copyright"
packages=$("${DOTNET:-dotnet}" nuget locals global-packages --list | sed 's/^global-packages: //' | tr -d '\r' | tr '\\' '/')
notices() {
  printf '\n%s\n%s\n\n' "$(printf '=%.0s' {1..80})" "$1"
  shift
  cat "$@" | tr -d '\r'
}
{
  tr -d '\r' < third-party-notices.txt
  skia=$(ls -d "$packages"/skiasharp.nativeassets.linux/*/ | sort -V | tail -1)
  net=$(ls -d "$packages"/microsoft.netcore.app.runtime.linux-x64/*/ | sort -V | tail -1)
  notices "SkiaSharp and HarfBuzzSharp - https://github.com/mono/SkiaSharp" "$skia"LICENSE.txt "$skia"THIRD-PARTY-NOTICES.txt
  notices ".NET - https://github.com/dotnet/runtime" "$net"LICENSE.TXT "$net"THIRD-PARTY-NOTICES.TXT
} > "$root/share/doc/twigline/third-party-notices.txt"
tail -c +23 ../src/app.ico > "$root/share/icons/hicolor/256x256/apps/twigline.png"

cat > "$root/bin/twigline" <<'END'
#!/bin/sh
exec /usr/lib/twigline/twigline "$@"
END

cat > "$root/share/applications/twigline.desktop" <<'END'
[Desktop Entry]
Type=Application
Name=Twigline
Comment=Git client
Exec=twigline
Icon=twigline
Terminal=false
Categories=Development;RevisionControl;
StartupWMClass=twigline
END

cat > "$out/control/control" <<END
Package: twigline
Version: ${version/-/\~}
Architecture: amd64
Maintainer: tahirtmzkn <94602159+tahirtmzkn@users.noreply.github.com>
Installed-Size: $(du -sk "$out/root" | cut -f1)
Depends: git, libc6, libx11-6, libice6, libsm6, libfontconfig1
Section: vcs
Priority: optional
Homepage: https://github.com/tahirtmzkn/twigline-for-git
Description: Graphical Git client
 Shows the commit graph and stages, commits, pushes, pulls, merges and rebases.
END

cd "$out"
pack() { tar --format=gnu --owner=0 --group=0 --numeric-owner --no-recursion "$@"; }
(cd root && find . -type d | sort) > dirs
printf './usr/bin/twigline\n./usr/lib/twigline/twigline\n' > programs
(cd root && find . -type f | sort | grep -vxFf ../programs) > files
pack -C root --mode=755 -cf data.tar -T dirs
pack -C root --mode=755 -rf data.tar -T programs
pack -C root --mode=644 -rf data.tar -T files
pack -C control --mode=755 -cf control.tar .
pack -C control --mode=644 -rf control.tar ./control
xz -9e -T0 data.tar control.tar
printf '2.0\n' > debian-binary

perl -e '
  binmode STDOUT;
  print "!<arch>\n";
  for my $name (@ARGV) {
    open my $in, "<:raw", $name or die "$name: $!";
    local $/;
    my $data = <$in>;
    printf "%-16s%-12d%-6d%-6d%-8s%-10d`\n", $name, time, 0, 0, "100644", length $data;
    print $data;
    print "\n" if length($data) % 2;
  }' debian-binary control.tar.xz data.tar.xz > "$deb"
echo "linux/$out/$deb"
