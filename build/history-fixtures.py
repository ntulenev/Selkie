"""Create the optional WPF history benchmark in a new directory."""
from pathlib import Path
import subprocess
import sys


def git(repo, *args, data=None):
    return subprocess.run(
        ["git", *args], cwd=repo, input=data, stdout=subprocess.PIPE, check=True
    ).stdout


def repository(parent, name):
    repo = parent / name
    repo.mkdir()
    git(repo, "init", "-b", "main")
    return repo


def file(path, text):
    return f"M 100644 inline {path}\ndata {len(text)}\n{text}\n"


def commit(index, subject, changes):
    branch = "side" if index % 100 == 50 else "main"
    timestamp = 1_000_000_000 + index * 7200
    header = (
        f"commit refs/heads/{branch}\nmark :{index}\n"
        f"committer Test <test@example.invalid> {timestamp} +0000\n"
        f"data {len(subject)}\n{subject}\n"
    )
    if branch == "side":
        header += f"from :{index - 1}\n"
    if index % 100 == 51:
        header += f"merge :{index - 1}\n"
    return (header + changes + "\n").encode("ascii")


def paths(count, padding=0):
    return "".join(
        file(f"lib/{i // 100}/{'a' * padding}Source{i:05}.cs", "test")
        for i in range(count)
    )


def create(root):
    root.mkdir(parents=True)
    repo = repository(root, "repo")
    with subprocess.Popen(["git", "fast-import", "--quiet"], cwd=repo, stdin=subprocess.PIPE) as proc:
        with proc.stdin:
            for index in range(1, 99999):
                change = file("record.txt", str(index))
                proc.stdin.write(commit(index, f"Update {index}", change))
            large = file("huge.txt", "example data line\n" * 200000)
            proc.stdin.write(commit(99999, "Generated patch", large))
            proc.stdin.write(commit(100000, "Bulk change", paths(10000)))
        if proc.wait():
            raise RuntimeError("Could not import the benchmark history")
    git(repo, "restore", "--source=HEAD", "--staged", "--worktree", ".")
    if git(repo, "rev-list", "--count", "HEAD").strip() != b"100000":
        raise RuntimeError("Unexpected history length")

    wide = repository(root, "wide")
    git(wide, "fast-import", "--quiet", data=commit(1, "Wide", paths(12000, 152)))
    # Keep the long paths in Git even on Windows installations with short paths.
    git(wide, "read-tree", "HEAD")
    git(wide, "update-index", "-z", "--skip-worktree", "--stdin", data=git(wide, "ls-files", "-z"))
    if git(wide, "status", "--porcelain"):
        raise RuntimeError("Expected a clean long-path fixture")
    print(root)


if __name__ == "__main__":
    create(Path(sys.argv[1]).resolve())
