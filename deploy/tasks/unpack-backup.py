"""Extract only the known regular files from a decrypted rehearsal backup."""
import pathlib
import shutil
import sys
import tarfile

target = pathlib.Path(sys.argv[1])
expected = {
    "database.dump", "manifest", "admin-password", "migrator-password", "app-password",
    "app-connection", "migrator-connection", "certificate-password", "sepa-key", "data-protection.pfx",
}
seen = set()
total = 0
with tarfile.open(fileobj=sys.stdin.buffer, mode="r|") as archive:
    for member in archive:
        if member.name == "." and member.isdir():
            continue
        name = member.name.removeprefix("./")
        if name not in expected or name in seen or not member.isfile():
            raise ValueError("Invalid backup entry")
        total += member.size
        if total > 512 * 1024 * 1024:
            raise ValueError("Local rehearsal backup exceeds 512 MiB")
        with archive.extractfile(member) as source, (target / name).open("xb") as output:
            shutil.copyfileobj(source, output)
        # Compose mounts individual secrets into a container with a different UID.
        # The host enclosing directory is private (0700), as in prepare-lab.sh.
        (target / name).chmod(0o600 if name in {"database.dump", "manifest"} else 0o644)
        seen.add(name)
if seen != expected or not (target / "manifest").read_text().startswith("format=comunitapp-lab-v1\n"):
    raise ValueError("Incomplete or incompatible rehearsal backup")
