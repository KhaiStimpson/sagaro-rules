# Third-party notices

Sagaro Rules is released under the [MIT License](LICENSE), Copyright (c) Khai Stimpson. Some of what it ships was written by others. This file lists that code, with the licence notices those licences ask to be kept. It ships in the VS Code and Visual Studio extensions, the `Sagaro.Rules.Cli` tool package and the Claude Code plugin.

The `Sagaro.Rules` analyzer package contains only Sagaro Rules' own code. It runs on the compiler's Roslyn and doesn't bundle it.

## The server (`sagaro-rules`)

The VS Code extension, the Visual Studio extension, the CLI tool package and the Claude Code plugin all bundle the same `sagaro-rules` build. These NuGet packages ship with it, every one under the MIT License (text below):

| Package | Version | Copyright |
|---|---|---|
| Microsoft.CodeAnalysis.Common, .CSharp, .CSharp.Workspaces, .Workspaces.Common, .Workspaces.MSBuild ([Roslyn](https://github.com/dotnet/roslyn)) | 5.12.0 | © Microsoft Corporation |
| Microsoft.Build.Locator | 1.11.2 | © Microsoft Corporation |
| Microsoft.Extensions.DependencyInjection(.Abstractions), .Logging(.Abstractions), .Options, .Primitives | 10.0.10 | © Microsoft Corporation |
| System.Composition (and its AttributedModel, Convention, Hosting, Runtime, TypedParts) | 10.0.10 | © Microsoft Corporation |
| System.CommandLine | 2.0.0 | © Microsoft Corporation |
| StreamJsonRpc | 2.26.66 | © Microsoft Corporation |
| Microsoft.VisualStudio.Threading.Only | 18.7.23 | © Microsoft Corporation |
| Microsoft.VisualStudio.Validation | 17.13.22 | © Microsoft Corporation |
| Microsoft.VisualStudio.SolutionPersistence | 1.0.52 | © Microsoft Corporation |
| .NET Framework support libraries in Roslyn's MSBuild build host (Microsoft.IO.Redist, System.Buffers, System.Memory, System.Numerics.Vectors, System.Runtime.CompilerServices.Unsafe, System.Text.Encodings.Web, System.Text.Json, System.Threading.Tasks.Extensions, System.IO.Pipelines, Microsoft.Bcl.AsyncInterfaces) | as shipped by Roslyn 5.12.0 | © Microsoft Corporation |
| [Humanizer.Core](https://github.com/Humanizr/Humanizer) | 2.14.1 | Copyright (c) .NET Foundation and Contributors |
| [MessagePack, MessagePack.Annotations](https://github.com/MessagePack-CSharp/MessagePack-CSharp) | 2.5.307 | Copyright (c) Yoshifumi Kawai and contributors |
| [Nerdbank.MessagePack](https://github.com/AArnott/Nerdbank.MessagePack) | 1.2.34 | Copyright (c) Andrew Arnott |
| [Nerdbank.Streams](https://github.com/AArnott/Nerdbank.Streams) | 2.13.16 | Copyright (c) Andrew Arnott |
| [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) | 13.0.4 | Copyright (c) James Newton-King |
| [PolyType](https://github.com/eiriktsarpalis/PolyType) | 1.3.1 | Copyright (c) Eirik Tsarpalis |

## The VS Code extension (`dist/extension.js`)

Bundled into the extension's JavaScript:

| Package | Version | Licence | Copyright |
|---|---|---|---|
| [vscode-jsonrpc](https://github.com/microsoft/vscode-languageserver-node) | 8.2.1 | MIT | Copyright (c) Microsoft Corporation |
| [yaml](https://github.com/eemeli/yaml) | 2.9.1 | ISC (text below) | Copyright Eemeli Aro <eemeli@gmail.com> |

## The webview (`webview.js`, `webview.css`, in both extensions)

| Component | Version | Licence | Copyright |
|---|---|---|---|
| [Preact](https://github.com/preactjs/preact) | 10.27.2 | MIT | Copyright (c) 2015-present Jason Miller |
| Gauge design kit (`theme.css`, `components.css`, vendored in `extensions/webview/src/styles/gauge/`) | commit 6189364 | MIT, as part of Sagaro Rules | Copyright (c) Khai Stimpson |

Gauge is Sagaro's own design system, by the same author, and is distributed here under this repository's MIT License.

## MIT License

> Copyright (c) &lt;year&gt; &lt;copyright holders&gt; (as listed above)
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## ISC License (yaml)

> Copyright Eemeli Aro <eemeli@gmail.com>
>
> Permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is hereby granted, provided that the above copyright notice and this permission notice appear in all copies.
>
> THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
