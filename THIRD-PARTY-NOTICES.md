# Parts from others

FamilyLinkWindows has the MIT licence, see `LICENSE`. The installed program also contains these parts, which belong to others. A name with a `*` stands for everything that begins like this.

| Part                            | What it is                                                                                  | Licence                                               |
| ------------------------------- | ------------------------------------------------------------------------------------------- | ----------------------------------------------------- |
| `Microsoft.Extensions.*`        | Libraries of .NET                                                                           | MIT, © .NET Foundation, Microsoft                     |
| `System.*`                      | Libraries of .NET                                                                           | MIT, © .NET Foundation, Microsoft                     |
| `Microsoft.Bcl.AsyncInterfaces` | A library of .NET                                                                           | MIT, © .NET Foundation, Microsoft                     |
| `Microsoft.Playwright`          | Controls the browser                                                                        | MIT, © Microsoft Corporation                          |
| `Microsoft.Windows.SDK.NET.Ref` | `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll`, which lead to functions of Windows | The terms of the Windows SDK, © Microsoft Corporation |

- **Libraries of .NET** contain parts from others themselves, which [their own list](https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT) names.
- **The driver of Playwright** is in the folder `.playwright\package` and has the Apache License 2.0. **Node.js** is in `.playwright\node`. Both have their licences, and those of what they contain, next to them.
- **The Windows SDK:** Microsoft allows passing on both files unchanged as a part of a program, see [its list](https://learn.microsoft.com/legal/windows-sdk/redist) and [its terms](https://aka.ms/WinSDKLicenseURL).
- **The icon** of the programs is a [free icon from Streamline](https://streamlinehq.com), with other colours, and a version of `family_link` from Google's [Material Symbols](https://github.com/google/material-design-icons), which has the [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0).
- **The installer** is made with [Inno Setup](https://jrsoftware.org/isinfo.php), © Jordan Russell and Martijn Laan.

## The MIT licence

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
