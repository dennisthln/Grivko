FROM oven/bun:1.3.14-alpine AS build
WORKDIR /app
COPY package.json bun.lock ./
RUN bun install --frozen-lockfile
COPY . .
# Nuxt produces the complete Nitro output before Bun occasionally keeps the
# build process alive due to an idle event-loop handle. Stop it only after the
# output exists so Docker can commit the finished build layer.
RUN bun run build > /tmp/nuxt-build.log 2>&1 & build_pid=$!; \
    for i in $(seq 1 90); do \
      if [ -f .output/server/index.mjs ]; then kill "$build_pid" 2>/dev/null || true; wait "$build_pid" 2>/dev/null || true; exit 0; fi; \
      sleep 1; \
    done; \
    cat /tmp/nuxt-build.log; exit 1

FROM oven/bun:1.3.14-alpine
WORKDIR /app
ENV NODE_ENV=production
ENV HOST=0.0.0.0
ENV PORT=3000
COPY --from=build /app/.output ./.output
EXPOSE 3000
CMD ["bun", ".output/server/index.mjs"]
