"""Package matching client and server components from the unified checkout."""
from __future__ import annotations
import argparse
import importlib.util
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

import package_client_release as client

ROOT = client.ROOT
spec = importlib.util.spec_from_file_location("server_release", ROOT / "Server/tools/package_release.py")
server = importlib.util.module_from_spec(spec)
spec.loader.exec_module(server)


def combine(target: str, client_path: Path, server_path: Path, output: Path) -> Path:
    prefix = server.mod_prefix(target)
    runtime = client.RUNTIMES[1 if target == "5.0be" else 0]
    if client.inspect_client_package(client_path)["runtime"] != runtime:
        raise ValueError("Client runtime does not match " + target)
    server.inspect_server_package(server_path, target)
    path = output / f"ConfigurationManager.zh-cn-Full-SPT-{target}.zip"
    names = set()
    with ZipFile(path, "x", compression=ZIP_DEFLATED) as result:
        for package in (client_path, server_path):
            with ZipFile(package) as archive:
                for entry in archive.infolist():
                    name = entry.filename
                    if name == prefix + "config.jsonc":
                        # Defaults are built into the server. Keep existing host settings intact.
                        name = server.HELP + "/config.example.jsonc"
                    if name.casefold() in names:
                        raise ValueError("Duplicate file: " + name)
                    names.add(name.casefold())
                    result.writestr(name, archive.read(entry))
        result.writestr("整合版安装说明.txt", (
            f"SPT {target} 单机整合版（F12 客户端 + 服务端）\n"
            "退出游戏和服务器，备份配置与译文，将整包解压到游戏根目录。需已安装对应版本的 ConfigurationManager。\n"
            "启动服务端和客户端，F12 → 汉化工作台 → 翻译游戏。单机自动验证本机进程，选择来源后即可编辑。\n"
            "服务端默认配置已内置。需要调整时将 服务端说明与工具/config.example.jsonc 复制到 "
            + prefix + "config.jsonc，已有配置请手动合并。\n"
            "Fika 玩家仅安装客户端包。服主另装服务器包，勿分发管理员密钥或整份运行目录。网页工作台可选。\n"
        ).encode("utf-8-sig"))
    with ZipFile(path) as archive:
        if archive.testzip() or prefix + "config.jsonc" in archive.namelist():
            raise ValueError("Invalid full package")
    return path


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    output = parser.parse_args().output.resolve()
    if not output.is_relative_to((ROOT / "releases").resolve()) or output.exists():
        raise ValueError("Choose a new directory inside releases/")
    client.publish_web()
    output.mkdir(parents=True)
    server.OUTPUT = output
    clients = [client.client_package(runtime, ROOT / binary, output)
               for runtime, binary in zip(client.RUNTIMES, ("bin/Release", "bin/IL2CPP/Release"))]
    packages = clients + [client.web_package(output)]
    for target in server.SERVER_TARGETS:
        standalone = server.server_package(target)
        packages.append(standalone)
        packages.append(combine(target, clients[1 if target == "5.0be" else 0], standalone, output))
    (output / "SHA256SUMS.txt").write_text("".join(
        client.sha(path.read_bytes()) + "  " + path.name + "\n" for path in packages), encoding="utf8")
    print(f"Verified {len(packages)} archives in {output}")


if __name__ == "__main__":
    main()
