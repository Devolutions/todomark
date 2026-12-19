Name: todomark
Version: %{app_version}
Release: 1
Summary: A desktop editor and command line for plain-text to-do lists
License: MIT
URL: https://github.com/Devolutions/todomark
Requires: libicu, openssl-libs, libX11, libICE, libSM, fontconfig, libglvnd-glx
%global debug_package %{nil}
%global _build_id_links none
%global __provides_exclude_from ^/opt/todomark/.*$
# The NativeAOT publish is already stripped; keep the packaged bits identical to the archive.
%global __os_install_post %{nil}

%description
Todomark is a desktop editor and command line for plain-text to-do lists.

%install
mkdir -p "%{buildroot}"
cp -a "%{payload}/opt" "%{payload}/usr" "%{buildroot}/"

%files
%dir /opt/todomark
%license /opt/todomark/LICENSE
/opt/todomark/Todomark
/opt/todomark/*.so*
/usr/bin/todomark
/usr/share/applications/todomark.desktop
/usr/share/mime/packages/todomark.xml
/usr/share/icons/hicolor/256x256/apps/todomark.png
