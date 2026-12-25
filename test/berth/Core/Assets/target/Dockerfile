FROM scratch AS base
COPY Dockerfile /base
FROM base AS build
COPY Dockerfile /build
FROM build AS final
COPY Dockerfile /final
