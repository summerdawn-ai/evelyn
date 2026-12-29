import { build } from "esbuild";

await build({
    entryPoints: ["client/dashboard.ts"],
    outdir: process.argv[2] ?? "obj/dashboard",
    bundle: true,
    minify: true,
    target: "es2022",
    format: "esm"
});
