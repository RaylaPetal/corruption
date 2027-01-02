import path from "node:path";
import { defineWorkersConfig, readD1Migrations } from "@cloudflare/vitest-pool-workers/config";

export default defineWorkersConfig(async () => {
  const migrations = await readD1Migrations(path.join(__dirname, "migrations"));
  return {
    test: {
      setupFiles: ["./test/apply-migrations.ts"],
      poolOptions: {
        workers: {
          wrangler: { configPath: "./wrangler.toml", environment: "local" },
          miniflare: {
            bindings: { TEST_MIGRATIONS: migrations },
            // The pool doesn't read `ratelimits` from wrangler.toml; mirror env.local's binding here.
            ratelimits: { LIMITER: { simple: { limit: 30, period: 60 } } },
          },
        },
      },
    },
  };
});
