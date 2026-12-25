# Memory checks in builds

A memory leak is easiest to fix on the day it is written. This page adds a check to your GitHub repository that starts your web app, sends
it requests, and fails the pull request when its .NET objects take more memory than you allow, with the types that grew.

It is one file, [memory-check.yml](memory-check.yml). You may copy this file into your own projects and change it freely. It runs on GitHub's Linux machines and uses `heapscope-cli` from nuget.org. HeapScope's own checks
run its steps as written, on an app that leaks and on one that does not.

## Add it

1. Copy [memory-check.yml](memory-check.yml) to `.github/workflows/memory-check.yml` in your repository.
2. Change the values under `env`:

   | Value | What to put there |
   |---|---|
   | `PROJECT` | Your web app's project file. |
   | `APP` | The file the build makes, usually the project's name with `.dll`. |
   | `READY_URL` | An address that answers without an error once the app is up. Keep the port, 5080. |
   | `REQUEST_URL`, `REQUEST_METHOD` | The request to send again and again. Pick one that does real work and that your app answers with a status from 200 to 299. A redirect, for example to a sign-in page, ends the check. |
   | `WARMUP_REQUESTS` | Requests before the first capture, in digits only. |
   | `REQUESTS` | Requests between the two captures, in digits only. |
   | `LIMIT` | How much the memory may grow: a size, such as `5MB`, or a percent, such as `10%`. |
   | `HEAPSCOPE_VERSION` | The version of HeapScope to use. It stays the same until you change it, so a new release never changes your builds. |

3. If your app needs another .NET version than 10, add it under `dotnet-version`, and keep `10.0.x` for HeapScope.
4. If your app needs a database or a setting, add it as you would for a test:
   [service containers](https://docs.github.com/actions/using-containerized-services/about-service-containers) and more lines under `env`.

Open a pull request, and the check runs. The table of what grew is in the run's summary, also when the check passes. The whole check may take 15
minutes; raise `timeout-minutes` if your app is slow to build or to answer.

## Choose the limit

Some growth is normal: caches fill, connections open. A leak grows with every request. So make the number of requests do the work: at 5,000
requests, a leak of only 2 KB each adds about 10 MB, while a healthy app hardly grows.

1. Run the check a few times as it is, and read how much the memory grew.
2. Run it with twice the `REQUESTS`. If the growth doubles too, your app already has a leak: fix that first, or the limit will hide it.
3. If the growth stays about the same, set `LIMIT` to about twice the largest number you saw, and to 2 MB or more, since small differences
   between runs are normal.
4. If the numbers jump around, raise `WARMUP_REQUESTS` until the caches are full before the first capture.

The limit decides how small a leak you find: 5 MB over 5,000 requests is about 1 KB for each request. To find smaller ones, send more requests.

The check compares two gcdumps. Taking one makes the app collect its garbage first, so what is only waiting to be collected does not count.
Only .NET objects count: memory that native libraries take does not.

## When it fails

The run's summary says whether the memory grew too much, and its table starts with the type that grew the most. To find out what keeps
those objects alive, do the same on your own machine:

1. Start the app, send it requests until its caches are full, and capture it:
   `heapscope-cli capture --pid <pid> --kind gcdump --out before.gcdump`.
2. Send many more, and capture it again: `heapscope-cli capture --pid <pid> --kind gcdump --out after.gcdump`.
3. See what grew: `heapscope-cli diff before.gcdump after.gcdump`.
4. Ask why the type that grew is still there: `heapscope-cli paths after.gcdump --type "<the type>"`, with its name as step 3 shows it.
5. Take a full dump, which knows more about each object: `heapscope-cli capture --pid <pid> --out app.dmp`. Then
   `heapscope-cli inspect app.dmp` looks for well-known causes, such as event handlers that were never removed.

Do not look for the growth in full dumps: they also hold garbage that is not collected yet. They also write the name of a type inside
another type in full, so find it there with `heapscope-cli summary app.dmp --filter <a part of its name>`.

If another step fails, the check did not get as far as comparing:

| Step | What it means | What to do |
|---|---|---|
| Prepare | A number of requests is not a number. | Write digits only, such as `5000`. |
| Install HeapScope | nuget.org could not be reached, or has no such version. | Check `HEAPSCOPE_VERSION`, and run the check again. |
| Build the app | Your app did not build. | Read the step's log. Your app may need another .NET version under `dotnet-version`. |
| Start the app | Nothing answered at `READY_URL`. | Read your app's output in the last step. If it is running, check the address, and that it listens on port 5080: your app's own settings may choose another one. |
| Warm up, or Send the load | The app answered a request with another status than 200 to 299, broke off its answer, took over 30 seconds, or stopped; or it could not be captured. | The step's log has the status or the reason, and the last step your app's output. If the app had more objects than a gcdump can hold, it grows a lot: send fewer requests to see what. |
| Compare, "could not compare" | `LIMIT` is not a size or a percent, or a capture is not complete. | Read the reason in the summary. If a capture is not complete, run the check again. |

## Do not upload the dumps

The workflow leaves its dumps on GitHub's machine, which is deleted after the run. Keep it that way: anyone who can read your repository
can download what a workflow uploads. A gcdump has the names of your types and how your objects refer to each other. A full dump, as in
"When it fails", has everything your app had in memory, secrets too.

The names of the types that grew appear in the log and the summary, and when your app does not start or a request fails, the last lines of
its own output appear in the log. Both are public if the repository is.

## Check one part only

`heapscope-cli diff` can narrow what counts. Change its line in the last step:

- `--filter MyApp.` counts only the types whose name has `MyApp.` in it.
- `--fail-on-growth-per-row` checks each type on its own against the limit, so a type that grows cannot hide behind one that shrinks.

It ends with 0 when the growth is within the limit, 2 when it is over, and another number when it could not compare. A capture of a very large
heap can miss objects; then it does not compare either, since a result would mean nothing.

## Other build systems

The check is four commands, and they work in any build that can run your app on Windows or Linux with the .NET 10 SDK:

```bash
dotnet tool install --global HeapScope.Cli
heapscope-cli capture --pid <pid> --kind gcdump --out before.gcdump
heapscope-cli capture --pid <pid> --kind gcdump --out after.gcdump
heapscope-cli diff before.gcdump after.gcdump --fail-on-growth 5MB
```

Warm the app up before the first capture, and send the load between the two. Take one more capture just before each, and do not use it: it
lets objects that only wait for their finalizer go. Name a version when you install it
(`--version`), so that a new release does not change your builds.
