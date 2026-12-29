import { readFileSync } from "node:fs";
import { build } from "esbuild";

// Keep the distribution notices with the embedded code and icons.
const licenses = ["wwwroot/icons.LICENSE.txt", "node_modules/marked/LICENSE", "node_modules/dompurify/LICENSE"]
    .map(file => readFileSync(file, "utf8")).join("\n");

await build({
    footer: { js: `/*\n${licenses}\n*/` },
    entryPoints: ["client/dashboard.ts"],
    outdir: process.argv[2] ?? "obj/dashboard",
    bundle: true,
    loader: { ".svg": "text" },
    minify: true,
    target: "es2022",
    format: "esm"
});
