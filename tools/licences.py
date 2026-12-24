"""python3 tools/licences.py OUT.txt : the licences of everything the game is built with, out of the packages it was built from. tools/windows.sh puts the result beside the game."""
import glob, os, re, sys

store = os.environ.get('NUGET_PACKAGES') or os.path.expanduser('~/.nuget/packages')
MIT = '''Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.'''
ZLIB = '''This software is provided 'as-is', without any express or implied warranty. In no event will the authors be held liable for any damages arising from the use of this software.

Permission is granted to anyone to use this software for any purpose, including commercial applications, and to alter it and redistribute it freely, subject to the following restrictions:
1. The origin of this software must not be misrepresented; you must not claim that you wrote the original software. If you use this software in a product, an acknowledgment in the product documentation would be appreciated but is not required.
2. Altered source versions must be plainly marked as such, and must not be misrepresented as being the original software.
3. This notice may not be removed or altered from any source distribution.'''


def package(name, *files):
    found = sorted(glob.glob(f'{store}/{name}/*/'))
    assert found, f'{name} is not in {store}: build the game first'
    texts = []
    for f in files:
        with open(found[-1] + f, encoding='utf-8-sig', errors='replace') as t:
            texts.append(t.read().strip())
    return '\n\n'.join(texts)


# name, whose, the text
parts = [
    ('.NET, the runtime the game is written for', package('microsoft.netcore.app.runtime.win-x64', 'LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')),
    ('SDL 3: window, keys, sound card, microphone', 'Copyright (C) 1997-2026 Sam Lantinga <slouken@libsdl.org>\n\n' + ZLIB),
    ('SDL3-CS', 'Copyright (c) 2024 ppy Pty Ltd\n\nMIT License\n\n' + MIT),
    ('Silk.NET: Vulkan', 'Copyright (c) .NET Foundation and Contributors\n\nMIT License\n\n' + MIT),
    ('Jolt Physics', 'Copyright 2021 Jorrit Rouwe\n\nMIT License\n\n' + MIT),
    ('JoltPhysicsSharp', 'Copyright (c) Amer Koleci and Contributors\n\nMIT License\n\n' + MIT),
    ('meshoptimizer and Alimer.Bindings.MeshOptimizer', package('alimer.bindings.meshoptimizer', 'LICENSE.md')),
    ('HarfBuzz and HarfBuzzSharp', package('harfbuzzsharp', 'LICENSE.txt')),
    ('SharpGLTF', 'Copyright (c) 2026 Vicente Penades\n\nMIT License\n\n' + MIT),
    ('StbImageSharp, StbImageWriteSharp, StbTrueTypeSharp', 'After the stb libraries of Sean Barrett. Public domain (Unlicense) or MIT, as you like.'),
    ('NVorbis', package('nvorbis', 'LICENSE')),
    ('NLayer', 'Copyright (c) Mark Heath, Andrew Ward\n\nMIT License\n\n' + MIT),
    ('ZstdSharp', 'Copyright (c) Oleg Stepanischev. After Zstandard, Copyright (c) Meta Platforms, Inc. and affiliates, BSD licence.\n\nMIT License\n\n' + MIT),
    ('Steam Audio, with TrueAudio Next by Advanced Micro Devices', 'Copyright 2017-2026 Valve Corporation\n\n' + package('steamaudio.net.natives', 'LICENSE.md')),
    ('SteamAudio.NET', package('steamaudio.net', 'LICENSE.md')),
    ('ONNX Runtime: runs the nets that see steps and hear words', package('microsoft.ml.onnxruntime', 'LICENSE', 'ThirdPartyNotices.txt')),
    ('RTMPose and RTMDet: the nets that see where feet and knees are', 'Copyright 2018-2026 OpenMMLab. Apache License 2.0; the text stands under Steam Audio above.'),
    ('Windows SDK and Visual C++ runtime', 'Copyright (c) Microsoft Corporation. Passed on unchanged, as Microsoft allows with programs that need them.'),
]
for text in sorted(glob.glob('*/Models/LICENCE*.txt')):          # a net that brings its own terms
    with open(text, encoding='utf-8') as t:
        parts.append((os.path.dirname(text).replace(os.sep, ', '), t.read().strip()))

with open(sys.argv[1], 'w', encoding='utf-8', newline='\r\n') as out:
    out.write('What RS Rider is built with, and under which licence. Who made the pictures, sounds and voices stands in "Credits.txt".\n\n' + '\n'.join('- ' + n for n, _ in parts) + '\n')
    for name, text in parts:
        out.write(f'\n\n{"=" * 78}\n{name}\n{"=" * 78}\n\n{re.sub(chr(13), "", text)}\n')
