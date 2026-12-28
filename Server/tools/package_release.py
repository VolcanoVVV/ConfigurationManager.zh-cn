"""Build server ZIPs and optional client ZIPs from verified Release binaries.

From the repository root: python tools/package_release.py --server-only
The file map is deliberately explicit so local translations, keys and caches
cannot enter a release merely because they exist in a developer's install.
"""

from __future__ import annotations

import hashlib
import importlib.util
import argparse
import re
import xml.etree.ElementTree as ET
from pathlib import Path
from posixpath import dirname, join, normpath, relpath
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


ROOT = Path(__file__).resolve().parents[1]
CLIENT = ROOT.parent
OUTPUT = ROOT / "releases"
SERVER_VERSION = ET.parse(ROOT / "SimpleTranslatorCS.csproj").findtext("./PropertyGroup/Version")
SERVER_TARGETS = {"4.0": ("SPT", "dist-4.0"), "4.1": ("SPT_Runtime", "dist"), "5.0be": ("SPT_Runtime", "dist-5.0be")}
HELP = "服务端说明与工具"
MANUALS = f"{HELP}/使用手册"
EDITOR = f"{HELP}/离线术语表编辑器"
SERVER_GUIDES = {
    "README.md": f"{HELP}/快速入门.md",
    "docs/PLAYER_GUIDE.zh-CN.md": f"{MANUALS}/玩家与服主管理手册.md",
    "docs/AI_MAINTAINER_GUIDE.zh-CN.md": f"{MANUALS}/AI与开发者指南.md",
    "docs/GLOSSARY_EDITOR.zh-CN.md": f"{MANUALS}/术语表使用说明.md",
    "docs/GLOSSARY_EDITOR_MAINTENANCE.zh-CN.md": f"{MANUALS}/术语表维护说明.md",
    "docs/VERSION_POLICY.zh-CN.md": f"{MANUALS}/版本号约定.md",
}
EDITOR_PAGE = "tools/glossary-editor/index.html"
EDITOR_SCRIPT = "tools/glossary-editor/glossary-editor.js"
SUPPORT_FILES = {
    **SERVER_GUIDES,
    EDITOR_PAGE: f"{EDITOR}/打开术语表编辑器.html",
    EDITOR_SCRIPT: f"{EDITOR}/术语表编辑器.js",
}
INSTALL_GUIDE = "服务端安装说明.txt"
LINK = re.compile(r'\[[^\]]+\]\(([^)]+)\)')


def mod_prefix(target: str) -> str:
    return f"{SERVER_TARGETS[target][0]}/user/mods/Volcano-SimpleTranslator/"


def load_client_release():
    source = CLIENT / "tools" / "package_client_release.py"
    if not source.is_file():
        raise FileNotFoundError("找不到统一仓库中的客户端打包脚本。仅打包服务端时请加 --server-only。")
    spec = importlib.util.spec_from_file_location("configurationmanager_client_release", source)
    release = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(release)
    return release


def add_file(archive: ZipFile, source: Path, target: str) -> None:
    if not source.is_file():
        raise FileNotFoundError(source)
    info = ZipInfo(target, (2026, 11, 26, 0, 0, 0))
    info.compress_type = ZIP_DEFLATED
    info.external_attr = 0o644 << 16
    archive.writestr(info, source.read_bytes())


def add_text(archive: ZipFile, target: str, value: str) -> None:
    info = ZipInfo(target, (2026, 11, 26, 0, 0, 0))
    info.compress_type = ZIP_DEFLATED
    info.external_attr = 0o644 << 16
    archive.writestr(info, value.encode("utf-8"))


def add_directory(archive: ZipFile, target: str) -> None:
    info = ZipInfo(target, (2026, 11, 26, 0, 0, 0))
    info.external_attr = (0o755 << 16) | 0x10
    archive.writestr(info, b"")


def add_user_guide(archive: ZipFile) -> None:
    for source, target in SERVER_GUIDES.items():
        def translate_link(match: re.Match) -> str:
            link = match[1]
            if "://" in link or link.startswith("#"):
                return match[0]
            path, anchor, section = link.partition("#")
            packaged = SUPPORT_FILES[normpath(join(dirname(source), path))]
            relative = relpath(packaged, dirname(target))
            return match[0][:match.start(1) - match.start()] + relative + anchor + section + ")"

        text = (ROOT / source).read_text(encoding="utf-8-sig")
        add_text(archive, target, LINK.sub(translate_link, text))
    page = (ROOT / EDITOR_PAGE).read_text(encoding="utf-8-sig")
    relative_script = relpath(SUPPORT_FILES[EDITOR_SCRIPT], EDITOR)
    add_text(archive, SUPPORT_FILES[EDITOR_PAGE], page.replace('src="glossary-editor.js"', f'src="{relative_script}"'))
    add_file(archive, ROOT / EDITOR_SCRIPT, SUPPORT_FILES[EDITOR_SCRIPT])


def server_package(target: str) -> Path:
    # Never publish the host's active configuration or legacy admin credentials.
    import json
    template = (ROOT / "config.jsonc").read_text(encoding="utf-8-sig")
    clean = re.sub(r"/\*.*?\*/|//[^\n]*", "", template, flags=re.S)
    defaults = dict(devMode=False, reportFile="cache/reports/translation-report.jsonc",
                    pullCooldownSeconds=180, includeOtherLocaleText=False, sourceIndexExcludedMods=[])
    if json.loads(clean) != defaults:
        raise ValueError("Server config.jsonc must contain only the distribution defaults")
    name = f"SimpleTranslatorCS-{SERVER_VERSION}-SPT-{target}.zip"
    destination = OUTPUT / name
    runtime, folder = SERVER_TARGETS[target]
    prefix = mod_prefix(target)
    with ZipFile(destination, "w") as archive:
        add_user_guide(archive)
        add_file(archive, ROOT / folder / "SimpleTranslatorCS.dll", prefix + "SimpleTranslatorCS.dll")
        add_text(archive, prefix + "config.jsonc", json.dumps(defaults, ensure_ascii=False, indent=4) + "\n")
        add_file(archive, ROOT / "glossary" / "eft.zh-CN.example.tsv", prefix + "glossary/eft.zh-CN.example.tsv")
        add_directory(archive, prefix + "translations/ch/")
        add_text(
            archive,
            INSTALL_GUIDE,
            f"SimpleTranslatorCS {SERVER_VERSION}，适用于 SPT {target}。\n\n"
            f"1. 停止服务器并备份原有模组目录，再将压缩包完整解压到游戏根目录，与已有的 {runtime} 文件夹合并。\n"
            f"2. 确认 DLL 位于 {prefix}SimpleTranslatorCS.dll。已有的自定义 config.jsonc 请与新版示例对照合并。\n"
            "3. 将现成译文放入模组的 translations/ch/，重启服务端。旧分层目录和 db/locales/ch/ 仍可原位读取。\n\n"
            f"独立部署的服务器直接将包内 {runtime}/user 合并到服务器根目录的 user。\n"
            f"快速入门见 {SUPPORT_FILES['README.md']}。打开 {SUPPORT_FILES[EDITOR_PAGE]} 可离线编辑术语表。\n"
            "API 翻译由使用者自费，费用以服务商账单为准。加载现成译文无需调用 API。\n",
        )
    return destination


def inspect_server_package(path: Path, target: str) -> None:
    with ZipFile(path) as archive:
        names = archive.namelist()
        prefix = mod_prefix(target)
        expected = {INSTALL_GUIDE, *SUPPORT_FILES.values(),
                    *(prefix + item for item in ("SimpleTranslatorCS.dll", "config.jsonc", "glossary/eft.zh-CN.example.tsv", "translations/ch/"))}
        if set(names) != expected or len(names) != len(expected):
            raise RuntimeError(f"Invalid package layout {path}: {set(names) ^ expected}")
        for name in SERVER_GUIDES.values():
            for link in LINK.findall(archive.read(name).decode("utf-8")):
                if "://" in link or link.startswith("#"):
                    continue
                if normpath(join(dirname(name), link.split("#", 1)[0])) not in expected:
                    raise RuntimeError(f"Broken manual link {name} -> {link}")
        html = archive.read(SUPPORT_FILES[EDITOR_PAGE]).decode("utf-8")
        if f'src="{relpath(SUPPORT_FILES[EDITOR_SCRIPT], EDITOR)}"' not in html:
            raise RuntimeError(f"Offline glossary editor script is not linked: {path}")
        if archive.testzip() is not None:
            raise RuntimeError(f"Corrupt ZIP: {path}")


def main() -> None:
    global OUTPUT
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=OUTPUT, help="Release folder within this project's releases directory")
    parser.add_argument("--server-only", action="store_true", help="Package the three server targets without the client repository")
    args = parser.parse_args()
    OUTPUT = args.output.resolve()
    if not OUTPUT.is_relative_to(ROOT / "releases"):
        raise ValueError("Release output must stay within this project's releases directory")
    OUTPUT.mkdir(exist_ok=True, parents=True)
    client_release = None if args.server_only else load_client_release()
    packages = [server_package(target) for target in SERVER_TARGETS]
    for target, path in zip(SERVER_TARGETS, packages):
        inspect_server_package(path, target)
    if client_release is not None:
        for runtime, binary in (("Mono-SPT4x", "bin/Release"), ("IL2CPP-SPT5.0be", "bin/IL2CPP/Release")):
            for language in client_release.CONTENT.LANGUAGES:
                path = client_release.client_package(runtime, CLIENT / binary, OUTPUT, language=language)
                client_release.inspect_client_package(path)
                packages.append(path)
    checksums = "".join(
        f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.name}\n"
        for path in packages
    )
    checksums_path = OUTPUT / "SHA256SUMS.txt"
    checksums_path.write_text(checksums, encoding="utf-8")
    if client_release is not None:
        client_release.inherit_release_permissions(checksums_path)
    for path in packages:
        print(f"{path.name}: {path.stat().st_size} bytes")
    print("SHA256SUMS.txt")


if __name__ == "__main__":
    main()
