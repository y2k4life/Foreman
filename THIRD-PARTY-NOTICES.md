# Third-party notices

Foreman includes code from the projects below. Their licenses require these notices to travel with the source and
with the built mod, its dashboard and the advisor.

## Utf8Json

Used in `Foreman/src/Foreman.Application/Json/`: the double-to-text conversion in `DoubleConversion/` is taken from
Utf8Json, and `JsonByteWriter` is modeled on its `JsonWriter`.
Source: https://github.com/neuecc/Utf8Json (commit 42a0067).

```
MIT License

Copyright (c) 2017 Yoshifumi Kawai

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## double-conversion

Utf8Json's `DoubleConversion` code, used in `Foreman/src/Foreman.Application/Json/DoubleConversion/`, is a C# port of
Google's double-conversion library.
Source: https://github.com/google/double-conversion

```
Copyright 2006-2011, the V8 project authors. All rights reserved.
Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

    * Redistributions of source code must retain the above copyright
      notice, this list of conditions and the following disclaimer.
    * Redistributions in binary form must reproduce the above
      copyright notice, this list of conditions and the following
      disclaimer in the documentation and/or other materials provided
      with the distribution.
    * Neither the name of Google Inc. nor the names of its
      contributors may be used to endorse or promote products derived
      from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## The dashboard and the advisor

The dashboard in the mod (`dashboard/`) is built from the npm packages below, and the advisor
(`Foreman.Advisor.exe`, also inside `foreman-advisor.mcpb`) from the .NET packages below. Each is used under its own
license; the main ones and their copyright holders are listed here, with their smaller dependencies under the same
kinds of license (mostly MIT, some ISC, BSD and Apache-2.0).

Dashboard:

| Package | License | Copyright |
|---|---|---|
| Next.js (`next`), SWR (`swr`) | MIT | Vercel, Inc. |
| React (`react`, `react-dom`) | MIT | Meta Platforms, Inc. and affiliates |
| Recharts (`recharts`) | MIT | recharts contributors |
| d3 (`d3-scale`, `d3-shape` and the other `d3-*` modules) | ISC | Mike Bostock |
| deck.gl (`@deck.gl/*`) | MIT | vis.gl contributors |
| Radix UI (`radix-ui`) | MIT | WorkOS |
| Lucide (`lucide-react`) | ISC | Lucide Icons and Contributors |
| next-themes | MIT | Paco Coursey |
| shadcn/ui (`shadcn`, and the components in `src/components/ui`) | MIT | shadcn |
| Tailwind CSS (`tailwindcss`) | MIT | Tailwind Labs, Inc. |
| tw-animate-css | MIT | Wombosvideo |
| earcut | ISC | Mapbox |
| tiny-sdf (`@mapbox/tiny-sdf`) | BSD-2-Clause | Mapbox, Inc. |
| class-variance-authority | Apache-2.0 | Joe Bell |
| `@swc/helpers` | Apache-2.0 | SWC contributors |
| tslib | 0BSD | Microsoft Corporation |
| Geist and Geist Mono fonts | SIL Open Font License 1.1 | Vercel, Inc. |

Advisor:

| Package | License | Copyright |
|---|---|---|
| Model Context Protocol C# SDK (`ModelContextProtocol*`) | Apache-2.0 | Model Context Protocol, a Series of LF Projects, LLC |
| `Microsoft.Extensions.*` | MIT | .NET Foundation and Contributors |
| .NET and ASP.NET Core runtimes (the exe is self-contained) | MIT | .NET Foundation and Contributors |

The .NET runtimes include further components; Microsoft lists them in its own notices:
https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT and
https://github.com/dotnet/aspnetcore/blob/main/THIRD-PARTY-NOTICES.txt

License texts: MIT https://opensource.org/license/mit, ISC https://opensource.org/license/isc-license-txt,
BSD-2-Clause https://opensource.org/license/bsd-2-clause, 0BSD https://opensource.org/license/0bsd,
Apache-2.0 https://www.apache.org/licenses/LICENSE-2.0, SIL Open Font License 1.1 https://openfontlicense.org.
