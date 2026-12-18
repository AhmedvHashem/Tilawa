"""Install the pinned Mutagen client and agent bundle for x64 Windows or Ubuntu."""
import hashlib
from pathlib import Path
import shutil
import sys
import tarfile
import tempfile
from urllib.request import urlretrieve

CHECKSUMS = {
    "windows": "3e237e77f69959ed520a0f877330a431507bb0a85d9da7919764ba0c87b702c7",
    "linux": "7735286c778cc438418209f24d03a64f3a0151c8065ef0fe079cfaf093af6f8f",
}


def main():
    system = {"win32": "windows", "linux": "linux"}[sys.platform]
    cli = "mutagen.exe" if system == "windows" else "mutagen"
    dest = Path.home() / ".local/bin"
    if shutil.which(cli) or (dest / cli).exists():
        return
    release = "https://github.com/mutagen-io/mutagen/releases/download/v0.18.1"
    with tempfile.TemporaryDirectory() as folder:
        archive = Path(folder) / "mutagen.tar.gz"
        print("Downloading Mutagen 0.18.1...")
        urlretrieve(f"{release}/mutagen_{system}_amd64_v0.18.1.tar.gz", archive)
        if hashlib.sha256(archive.read_bytes()).hexdigest() != CHECKSUMS[system]:
            sys.exit("Mutagen archive checksum failed")
        dest.mkdir(parents=True, exist_ok=True)
        with tarfile.open(archive) as bundle:
            for name in ("mutagen-agents.tar.gz", cli):
                with bundle.extractfile(name) as src, (dest / name).open("wb") as out:
                    shutil.copyfileobj(src, out)
        (dest / cli).chmod(0o755)


if __name__ == "__main__":
    main()
