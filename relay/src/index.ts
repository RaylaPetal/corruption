import { closeSeasons, handle, purgeDeleted } from "./app";
import { seasonOf } from "./rules";
import type { Env } from "./env";

// The entry file exports the handlers and nothing else: the runtime refuses any other export.
export default {
  fetch(request: Request, env: Env, ctx: ExecutionContext): Promise<Response> {
    return handle(request, env, Math.floor(Date.now() / 1000), { cacheTop: true, ctx });
  },
  scheduled(_controller: ScheduledController, env: Env, ctx: ExecutionContext): void {
    const now = Math.floor(Date.now() / 1000);
    ctx.waitUntil(Promise.all([purgeDeleted(env, now), closeSeasons(env, seasonOf(now))]));
  },
} satisfies ExportedHandler<Env>;
