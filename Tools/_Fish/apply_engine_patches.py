#!/usr/bin/env python3
"""Накладывает Fish-патчи на RobustToolbox до сборки движка.

Подмодуль указывает на upstream SHA, поэтому правки движка нельзя запушить
вместе с репозиторием. Скрипт идемпотентно применяет нужные изменения к
исходникам перед компиляцией Robust.Shared.
"""

from __future__ import annotations

import os
import sys
import time
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]
VARIANTIZATION = ROOT / "RobustToolbox" / "Robust.Shared" / "Prototypes" / "PrototypeManager.Variantization.cs"
PROTOTYPE_MANAGER = ROOT / "RobustToolbox" / "Robust.Shared" / "Prototypes" / "PrototypeManager.cs"
LOCK_PATH = ROOT / "RobustToolbox" / ".fish-engine-patch.lock"

OLD_REGISTER = """    private void RegisterVariantCollection(KindData kindData, List<string> collectionVariants)
    {
        if (kindData.UnfrozenVariants == null)
        {
            kindData.UnfrozenVariants = kindData.Variants.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToList());
        }

        kindData.UnfrozenVariants.EnsureCapacity(kindData.UnfrozenVariants.Count + collectionVariants.Count);

        foreach (var collectionMember in collectionVariants)
        {
            kindData.UnfrozenVariants[collectionMember] = collectionVariants;
        }
    }
"""

NEW_REGISTER = """    private void RegisterVariantCollection(KindData kindData, List<string> collectionVariants)
    {
        // Fish-start - LoadDirectory читает YAML через AsParallel, словарь вариантов нельзя менять без блокировки
        lock (kindData.VariantLock)
        {
            if (kindData.UnfrozenVariants == null)
            {
                kindData.UnfrozenVariants = kindData.Variants.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToList());
            }

            kindData.UnfrozenVariants.EnsureCapacity(kindData.UnfrozenVariants.Count + collectionVariants.Count);

            foreach (var collectionMember in collectionVariants)
            {
                kindData.UnfrozenVariants[collectionMember] = collectionVariants;
            }
        }
        // Fish-end
    }
"""

OLD_FIELD = """            public Dictionary<string, List<string>>? UnfrozenVariants;
"""

NEW_FIELD = """            public Dictionary<string, List<string>>? UnfrozenVariants;

            // Fish-edit - сериализация параллельной регистрации вариантов
            public readonly object VariantLock = new();
"""


def acquire_lock() -> int:
    deadline = time.time() + 60
    while True:
        try:
            fd = os.open(LOCK_PATH, os.O_CREAT | os.O_EXCL | os.O_RDWR)
            os.write(fd, str(os.getpid()).encode("ascii"))
            return fd
        except FileExistsError:
            if time.time() >= deadline:
                raise TimeoutError(f"Timed out waiting for {LOCK_PATH}")
            time.sleep(0.1)


def release_lock(fd: int) -> None:
    os.close(fd)
    try:
        LOCK_PATH.unlink()
    except FileNotFoundError:
        pass


def replace_once(path: Path, old: str, new: str, already: str) -> None:
    text = path.read_text(encoding="utf-8")
    if already in text:
        return
    if old not in text:
        raise RuntimeError(f"{path} no longer matches the expected RobustToolbox source")
    path.write_text(text.replace(old, new, 1), encoding="utf-8")


def apply_patches() -> None:
    replace_once(VARIANTIZATION, OLD_REGISTER, NEW_REGISTER, "lock (kindData.VariantLock)")
    replace_once(PROTOTYPE_MANAGER, OLD_FIELD, NEW_FIELD, "public readonly object VariantLock")


def main() -> int:
    if not VARIANTIZATION.is_file() or not PROTOTYPE_MANAGER.is_file():
        print("RobustToolbox prototype sources are missing", file=sys.stderr)
        return 1

    fd = acquire_lock()
    try:
        apply_patches()
    finally:
        release_lock(fd)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
