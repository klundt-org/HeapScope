# A dump from a container

How to take a full dump of a .NET process in a Linux container and open it in HeapScope, on Windows or on Linux. The commands below are
run as written by HeapScope's own checks, with Microsoft's .NET 10 images: Docker with an ordinary, an Alpine and a chiseled one, Kubernetes
with an ordinary one.

A full dump holds everything the process has in memory, passwords and customer data included. Keep it where you would keep those, and
delete it when you are done. The process is paused while its dump is written, usually for some seconds, so a health check that is quick to
restart a container can do so in the middle: raise its limit first when you can.

## Before you start

- **Room.** The dump is about as large as the memory the process uses, and `/tmp` in the container must have room for it. To write it to a
  mounted volume instead, change `/tmp/app.dmp` in the commands.
- **The tool.** The commands use Microsoft's `dotnet-dump`, one file of about 15 MB that needs nothing installed. For an Alpine image take
  `https://aka.ms/dotnet-dump/linux-musl-x64` instead of the address below.
- **The names.** Put your container's or pod's name in place of `my-app`. The process is number 1 when the container starts your app directly;
  if it does not, `/tmp/dotnet-dump ps` in the container lists the .NET processes.
- **The processor.** HeapScope opens a dump on a machine with the same kind of processor: x64 on x64.

In Windows PowerShell, type `curl.exe` instead of `curl`.

## Docker

```bash
curl -fsSL -o dotnet-dump https://aka.ms/dotnet-dump/linux-x64
docker cp dotnet-dump my-app:/tmp/dotnet-dump
docker exec --user 0 my-app chmod 755 /tmp/dotnet-dump
docker exec my-app /tmp/dotnet-dump collect --process-id 1 --type Full --output /tmp/app.dmp
docker cp my-app:/tmp/app.dmp app.dmp
docker exec --user 0 my-app rm /tmp/app.dmp /tmp/dotnet-dump
```

An image without a shell (chiseled or distroless) has no `chmod` and no `rm`: leave out those two lines. On Linux, run
`chmod 755 dotnet-dump` before the copy instead. The copied files go when the container is removed.

## Kubernetes

```bash
curl -fsSL -o dotnet-dump https://aka.ms/dotnet-dump/linux-x64
kubectl cp dotnet-dump my-app:/tmp/dotnet-dump
kubectl exec my-app -- chmod 755 /tmp/dotnet-dump
kubectl exec my-app -- /tmp/dotnet-dump collect --process-id 1 --type Full --output /tmp/app.dmp
kubectl cp my-app:/tmp/app.dmp app.dmp
kubectl exec my-app -- rm /tmp/app.dmp /tmp/dotnet-dump
```

Add `--namespace` and `--container` as your pod needs them. `kubectl cp` needs `tar` in the image, so this does not work with a chiseled or
distroless one; Microsoft's [dotnet-monitor](https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-monitor) runs beside the app for that.

## Open it on Windows

To read a Linux dump, HeapScope on Windows needs one file from Microsoft: the DAC for the dump's .NET version (about 1.3 MB). Downloads are
off until you allow them:

- in the app, turn on **Download missing DACs from Microsoft** on the Settings page, then open the dump;
- on the command line, add `--allow-symbol-server`: `heapscope-cli summary app.dmp --allow-symbol-server`.

Microsoft is asked for that one file, by its name and build id; the dump's contents are never sent. HeapScope keeps the file in its data folder, so the
next dump of the same .NET build opens without a download, also after you turn downloads off. Purge all deletes it.

This works for the .NET that Microsoft builds, which its container images hold, the Alpine ones included. **A .NET that a Linux distribution
builds** (Ubuntu's `dotnet-runtime` package, for example) has no such file at Microsoft: HeapScope says so, and the dump opens on Linux only.

## Open it on Linux

HeapScope or `heapscope-cli` on Linux opens the dump when the same .NET build is installed there, or with the DAC copied from the
container. [INSTALL.md](../INSTALL.md#a-missing-dac) says where it looks and how to copy one. A dump from an Alpine image is the exception:
the file that reads it does not load on an ordinary Linux system, so open it on Windows.

## Comparing two dumps

A Linux dump does not record when it was taken. HeapScope shows the file's time, which copying the file changes: choose the earlier dump as
the baseline yourself. Take both dumps from one run of the container. After a restart it is another process, though it has number 1 again.
HeapScope says so from .NET 8 on. It cannot tell in dumps of .NET 6 or 7, and says that instead.
