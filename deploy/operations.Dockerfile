FROM alpine:3.25
RUN apk add --no-cache age python3 postgresql17-client
COPY --chmod=755 deploy/tasks/ /tasks/
ENTRYPOINT ["sh"]
