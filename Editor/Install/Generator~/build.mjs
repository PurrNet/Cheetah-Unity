// The installer's generator, built with .NET and copied into the package, which needs no .NET to use it:
// Installer/PurrNet.Cheetah.Install.Generator.dll (PurrInstallManifest.cs; notes/unity/install-purrnet.md).
//
//   node unity/dev.purrnet.cheetah/Editor/Install/Generator~/build.mjs          builds it (dotnet), copies it in, and
//                                                                               records what it was built from
//   node unity/dev.purrnet.cheetah/Editor/Install/Generator~/build.mjs --check  says whether the DLL in the package is
//                                                                               the one its sources build, with no .NET
//                                                                               (CTest purr_unity_install_generator_fresh)
//   node unity/dev.purrnet.cheetah/Editor/Install/Generator~/build.mjs --test   runs it on projects made for each case
//                                                                               (Test/, CTest purr_unity_install_generator)
//
// A change to the generator is committed with the DLL built again from it.

import { createHash } from "node:crypto";
import { execFileSync } from "node:child_process";
import { copyFileSync, existsSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
// In a folder of the package that is in no assembly, so Unity runs it in every compile of the project
const shipped = join(dirname(here), "..", "..", "Installer", "PurrNet.Cheetah.Install.Generator.dll");
const record = join(here, "built-from.txt");
const project = join(here, "PurrNet.Cheetah.Install.Generator.csproj");
const urlFile = join(here, "PurrInstallUrl.g.cs");

// PurrInstall.Url, the one address PurrNet is added from, as the generator's source has it: the generator runs in the
// compile of the project's own scripts, which can't see an internal constant of the installer's assembly
function urlSource() {
    const line = readFileSync(join(dirname(here), "PurrInstall.cs"), "utf8").split(/\r?\n/).find((l) => /const string Url = "/.test(l));
    if (!line) throw new Error("PurrInstall.cs has no `const string Url = \"...\"`: the generator adds the address it holds");
    return "// Written by build.mjs from PurrInstall.cs's Url: edit that, and build the generator again\n" +
        "namespace PurrNet.Cheetah.Install\n{\n    static class PurrInstallUrl\n    {\n        internal " + line.trim() + "\n    }\n}\n";
}

// The generator's source and project, each with git's line endings
function sources() {
    const hash = createHash("sha256");
    for (const name of ["PurrInstallManifest.cs", "PurrInstallUrl.g.cs", "PurrNet.Cheetah.Install.Generator.csproj"]) {
        hash.update(name + "\0");
        hash.update(readFileSync(join(here, name), "utf8").replaceAll("\r\n", "\n") + "\0");
    }
    return hash.digest("hex");
}

const digest = (path) => (existsSync(path) ? createHash("sha256").update(readFileSync(path)).digest("hex") : "none");

if (process.argv.includes("--check")) {
    if (!existsSync(urlFile) || readFileSync(urlFile, "utf8").replaceAll("\r\n", "\n") !== urlSource()) {
        console.error("The installer's generator in dev.purrnet.cheetah adds another address than PurrInstall.Url: " +
            "run `node unity/dev.purrnet.cheetah/Editor/Install/Generator~/build.mjs` and commit the DLL with it");
        process.exit(1);
    }
    const said = existsSync(record) ? readFileSync(record, "utf8").split(/\r?\n/) : [];
    const stale = Object.entries({ sources: sources(), dll: digest(shipped) }).filter(([key, value]) => !said.includes(`${key} ${value}`));
    if (stale.length) {
        console.error(`The installer's generator in dev.purrnet.cheetah isn't built from its sources as they are (${stale.map(([k]) => k).join(", ")} differ): ` +
            "run `node unity/dev.purrnet.cheetah/Editor/Install/Generator~/build.mjs` and commit the DLL with them");
        process.exit(1);
    }
    process.exit(0);
}

if (process.argv.includes("--test")) {
    execFileSync("dotnet", ["run", "--project", join(here, "Test"), "-c", "Release", "--nologo"], { stdio: "inherit" });
    process.exit(0);
}

writeFileSync(urlFile, urlSource());
execFileSync("dotnet", ["build", project, "-c", "Release", "-nologo", "-v", "quiet"], { stdio: "inherit" });
copyFileSync(join(here, "bin", "Release", "netstandard2.0", "PurrNet.Cheetah.Install.Generator.dll"), shipped);
writeFileSync(record, `sources ${sources()}\ndll ${digest(shipped)}\n`);
