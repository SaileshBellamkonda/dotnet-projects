# Third-Party Notices

This repository's [MIT license](LICENSE) covers the GoldBull source code only. It does not extend to,
and does not grant any rights in, third-party software referenced or locally installed alongside it.

<!--
	Maintainer note (stripped before packaging — see scripts/pwsh/New-PackageThirdPartyNotices.ps1): sections
	below may ship inside the NuGet package of the project they describe. Keep each section limited to what an
	external consumer of that package needs to know — avoid repo-internal file paths, MSBuild property or flag
	names, or other implementation detail that has no meaning outside this repository.

	Only lines starting with "## " split sections, so a section may hold "### " subsections (used where one package
	carries more than one third-party notice). Section headings are matched exactly by the packaging script and passed
	through MSBuild: keep them unique and free of the characters $ @ % ; ' and &. The version named in a body
	(ntc-templates) is the one the vendor template folders hold: bump it here whenever they are regenerated (run the
	sync script, which runs the converter), and re-read the upstream LICENSE file when regenerating. The same holds for the font
	releases named under Fonts when font files are replaced, and for the script versions
	and license texts under Scripts when the vendored scripts are regenerated. Sections whose heading
	contains "(repository only" describe files that stay in the repository; they have no packaging target and are never
	extracted.
-->

## SAP Connector for Microsoft .NET 3.1 (NCo 3.1)

This package depends on SAP Connector for Microsoft .NET 3.1 (NCo 3.1) at build and runtime. SAP NCo is
proprietary, licensed by SAP directly to holders of an S-user account under SAP's own terms — it is not
MIT-licensed, not redistributable, and is never included in this repository or in any package built from it.
Using this package requires separately obtaining SAP NCo under your own SAP license from SAP directly.

## ntc-templates

This package bundles a subset of the template files and the index of ntc-templates (https://github.com/networktocode/ntc-templates),
version v9.3.0, converted to the template syntax of the TextExtract engine. Only the templates of the platforms of this package's
drivers are included: the rows of the index for the other platforms are removed, and so are the templates that only those rows
name. The files are modified: each one carries a change notice that names its source file and the release and states the change
(converted to the TextExtract syntax; otherwise unmodified; for the index also that the rows of the other platforms were removed),
and the upstream LICENSE file is shipped with them. A template that was changed by hand after the conversion says so in its
change notice, in place of "otherwise unmodified", with the words "modified for" and what was changed. ntc-templates is licensed under the Apache License, Version 2.0. Upstream's
license notice is reproduced below, followed by the full text of the license.

```text
Copyright 2015 Jason Edelman <jason@networktocode.com>
Network to Code, LLC

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.

You may obtain a copy of the License at

   http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```

Full text of the Apache License, Version 2.0:

```text
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
```


## Oxidized

This package contains one configuration rule, which it puts in force in the configuration normalizer of NetTiller, whose expression follows
a rule of Oxidized (https://github.com/ytti/oxidized, release 0.37.0): the pattern that recognises the line that holds only a time stamp,
which Huawei VRP prints inside the configuration. The rule is translated from Ruby to .NET and generalised; the rest of the package was
written independently, apart from the converted templates. Oxidized is licensed under the Apache License,
Version 2.0. Upstream's license notice is reproduced below, followed by the full text of the license.

```text
Copyright
2013-2015 Saku Ytti <saku@ytti.fi>
2013-2015 Samer Abdel-Hafez <sam@arahant.net>

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

  http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```

Full text of the Apache License, Version 2.0:

```text
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
```

## OpenConfig gNMI and gNOI protocol definitions

This package contains code generated from protocol definition files of OpenConfig. The definition files were used
unmodified, at these revisions:

- gNMI (https://github.com/openconfig/gnmi), release v0.14.1
- gNOI (https://github.com/openconfig/gnoi), release v0.8.0
- Bootz (https://github.com/openconfig/bootz), release v0.6.1
- gNSI (https://github.com/openconfig/gnsi), release v1.9.0

The definitions and the code generated from them are licensed under the Apache License, Version 2.0, and not under
the license of the package. None of the four repositories has a NOTICE file. One definition file, of gNOI, has no
header of its own and is covered by the license of its repository. The other files carry the following notice, each
with its own years:

```text
Copyright 2016, 2017, 2018, 2021, 2022, 2023, 2024 Google Inc. All Rights Reserved.

Licensed under the Apache License, Version 2.0 (the "License");
you may not use this file except in compliance with the License.
You may obtain a copy of the License at

   http://www.apache.org/licenses/LICENSE-2.0

Unless required by applicable law or agreed to in writing, software
distributed under the License is distributed on an "AS IS" BASIS,
WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
See the License for the specific language governing permissions and
limitations under the License.
```

The gRPC and protocol buffers libraries that the package depends on are referenced, not bundled. They come from the
package feed under their own licenses, among them Grpc.Net.Client, Grpc.Net.Common and Grpc.Core.Api (Apache-2.0) and
Google.Protobuf (BSD-3-Clause).

Full text of the Apache License, Version 2.0:

```text
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
```

## Fonts

This package ships two font families as static web assets, unmodified from their upstream releases:

- Inter 4.1 (https://github.com/rsms/inter), the variable font. Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter)
- JetBrains Mono 2.304 (https://github.com/JetBrains/JetBrainsMono), the regular, medium and bold fonts.
  Copyright 2020 The JetBrains Mono Project Authors (https://github.com/JetBrains/JetBrainsMono)

The fonts are licensed under the SIL Open Font License, Version 1.1, not under the license of the package. The license
file of each family, OFL.txt, is shipped in the folder of its font files. The full text of the license follows.

```text
-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION AND CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

## Scripts

This package ships the code editor CodeMirror, with the parser library Lezer, and the charting library Apache ECharts
as static web assets, so that a browser loads them from the application instead of a content delivery network. They are
not licensed under the license of the package. The imports inside the modules of CodeMirror and Lezer are changed to
relative addresses, and one line of @codemirror/view is changed so that the editor takes the nonce of the page for its style
element from `window.lumeoCdn.cspNonce` (a comment in the file marks it, and the licence is unchanged); the files are
otherwise those of the upstream releases named below.

### CodeMirror and Lezer

The following packages are licensed under the MIT License. Each license text is given once, below the packages it comes with.

@codemirror/autocomplete 6.20.4, @codemirror/commands 6.11.2, @codemirror/lang-json 6.0.2, @codemirror/language 6.13.1, @codemirror/search 6.7.3, @codemirror/state 6.7.6, @codemirror/streamparser 6.0.0, @codemirror/theme-one-dark 6.1.3, @codemirror/view 6.44.2:

```text
MIT License

Copyright (C) 2018-2021 by Marijn Haverbeke <marijn@haverbeke.berlin> and others

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

@lezer/common 1.5.7, @lezer/highlight 1.2.5, @lezer/lr 1.4.13:

```text
MIT License

Copyright (C) 2018 by Marijn Haverbeke <marijn@haverbeke.berlin> and others

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

@lezer/json 1.0.3:

```text
MIT License

Copyright (C) 2020 by Marijn Haverbeke <marijn@haverbeke.berlin>, Arun Srinivasan <rulfzid@gmail.com>, and others

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

@marijn/find-cluster-break 1.0.4:

```text
MIT License

Copyright (C) 2024 by Marijn Haverbeke <marijn@haverbeke.berlin>

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

crelt 1.0.7:

```text
Copyright (C) 2020 by Marijn Haverbeke <marijn@haverbeke.berlin>

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

style-mod 4.1.5:

```text
Copyright (C) 2018 by Marijn Haverbeke <marijn@haverbeke.berlin> and others

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

w3c-keyname 2.2.8:

```text
Copyright (C) 2016 by Marijn Haverbeke <marijn@haverbeke.berlin> and others

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
```

### Apache ECharts

Apache ECharts 5.6.0 is licensed under the Apache License, Version 2.0. Its NOTICE file:

```text
Apache ECharts
Copyright 2017-2024 The Apache Software Foundation

This product includes software developed at
The Apache Software Foundation (https://www.apache.org/).
```

Its LICENSE file:

```text
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.





========================================================================
Apache ECharts Subcomponents:

The Apache ECharts project contains subcomponents with separate copyright
notices and license terms. Your use of the source code for these
subcomponents is also subject to the terms and conditions of the following
licenses.

BSD 3-Clause (d3.js):
The following files embed [d3.js](https://github.com/d3/d3) BSD 3-Clause:
    `/src/chart/treemap/treemapLayout.ts`,
    `/src/chart/tree/layoutHelper.ts`,
    `/src/chart/graph/forceHelper.ts`,
    `/src/util/number.ts`
See `/licenses/LICENSE-d3` for details of the license.
```

Apache ECharts embeds code of d3.js, under this license:

```text
Copyright 2010-2016 Mike Bostock
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

* Redistributions of source code must retain the above copyright notice, this
  list of conditions and the following disclaimer.

* Redistributions in binary form must reproduce the above copyright notice,
  this list of conditions and the following disclaimer in the documentation
  and/or other materials provided with the distribution.

* Neither the name of the author nor the names of contributors may be used to
  endorse or promote products derived from this software without specific prior
  written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### zrender

The built file of Apache ECharts includes zrender 5.6.1, under the BSD 3-Clause License:

```text
BSD 3-Clause License

Copyright (c) 2017, Baidu Inc.
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

* Redistributions of source code must retain the above copyright notice, this
  list of conditions and the following disclaimer.

* Redistributions in binary form must reproduce the above copyright notice,
  this list of conditions and the following disclaimer in the documentation
  and/or other materials provided with the distribution.

* Neither the name of the copyright holder nor the names of its
  contributors may be used to endorse or promote products derived from
  this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### tslib

The built file of Apache ECharts includes helper functions of tslib, under this license:

```text
Copyright (c) Microsoft Corporation.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES WITH
REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF MERCHANTABILITY
AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT,
INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM
LOSS OF USE, DATA OR PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR
OTHER TORTIOUS ACTION, ARISING OUT OF OR IN CONNECTION WITH THE USE OR
PERFORMANCE OF THIS SOFTWARE.
```

## DurableTask

This package contains a modified copy of the class RetryProxy of DurableTask.Core
(https://github.com/Azure/durabletask), Copyright Microsoft Corporation. The copy is changed for the activity
proxies of this package. DurableTask is licensed under the Apache License, Version 2.0, and not under the license of
the package. The full text of that license follows.

```text
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
```

## DatabaseTool

This package is a .NET tool, so it contains the assemblies of the libraries it runs on. They are not licensed under
the license of this package. Their notices and license texts follow.

### Npgsql

Npgsql 10.0.4 (https://github.com/npgsql/npgsql), licensed under the PostgreSQL License.

```text
Copyright (c) 2002-2025, Npgsql

Permission to use, copy, modify, and distribute this software and its
documentation for any purpose, without fee, and without a written agreement
is hereby granted, provided that the above copyright notice and this
paragraph and the following two paragraphs appear in all copies.

IN NO EVENT SHALL NPGSQL BE LIABLE TO ANY PARTY FOR DIRECT, INDIRECT,
SPECIAL, INCIDENTAL, OR CONSEQUENTIAL DAMAGES, INCLUDING LOST PROFITS,
ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN IF
Npgsql HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

NPGSQL SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING, BUT NOT LIMITED
TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR
PURPOSE. THE SOFTWARE PROVIDED HEREUNDER IS ON AN "AS IS" BASIS, AND Npgsql
HAS NO OBLIGATIONS TO PROVIDE MAINTENANCE, SUPPORT, UPDATES, ENHANCEMENTS,
OR MODIFICATIONS.
```

### .NET libraries

Microsoft.Extensions.DependencyInjection.Abstractions 10.0.16 and Microsoft.Extensions.Logging.Abstractions 10.0.16
(https://github.com/dotnet/dotnet), licensed under the MIT License.

```text
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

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

## testcontainers-dotnet

This package is built from a modified copy of the source of testcontainers-dotnet
(https://github.com/testcontainers/testcontainers-dotnet), version 4.17.0. The copied files keep the copyright line of
their authors and say that they were changed. testcontainers-dotnet is licensed under the MIT License, which follows.

```text
The MIT License (MIT)

Copyright (c) 2019 - 2026 Andre Hofmeister and other authors

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

## distribution-reference

This package contains code taken from distribution/reference (https://github.com/distribution/reference) at commit
8c942b0459dfdcc5b6685581dd0a5a470f615bff, and changed: the regular expression that matches a container image reference,
from reference.go, written out as one .NET regular expression with named groups; and the split of an image name into
registry and repository, which follows part of normalize.go, is written in C# and adds no default domain or repository
prefix. Both came with testcontainers-dotnet. distribution/reference is licensed under the Apache License, Version 2.0,
and has no NOTICE file. The full text of the license follows.

```text
                                 Apache License
                           Version 2.0, January 2004
                        http://www.apache.org/licenses/

   TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

   1. Definitions.

      "License" shall mean the terms and conditions for use, reproduction,
      and distribution as defined by Sections 1 through 9 of this document.

      "Licensor" shall mean the copyright owner or entity authorized by
      the copyright owner that is granting the License.

      "Legal Entity" shall mean the union of the acting entity and all
      other entities that control, are controlled by, or are under common
      control with that entity. For the purposes of this definition,
      "control" means (i) the power, direct or indirect, to cause the
      direction or management of such entity, whether by contract or
      otherwise, or (ii) ownership of fifty percent (50%) or more of the
      outstanding shares, or (iii) beneficial ownership of such entity.

      "You" (or "Your") shall mean an individual or Legal Entity
      exercising permissions granted by this License.

      "Source" form shall mean the preferred form for making modifications,
      including but not limited to software source code, documentation
      source, and configuration files.

      "Object" form shall mean any form resulting from mechanical
      transformation or translation of a Source form, including but
      not limited to compiled object code, generated documentation,
      and conversions to other media types.

      "Work" shall mean the work of authorship, whether in Source or
      Object form, made available under the License, as indicated by a
      copyright notice that is included in or attached to the work
      (an example is provided in the Appendix below).

      "Derivative Works" shall mean any work, whether in Source or Object
      form, that is based on (or derived from) the Work and for which the
      editorial revisions, annotations, elaborations, or other modifications
      represent, as a whole, an original work of authorship. For the purposes
      of this License, Derivative Works shall not include works that remain
      separable from, or merely link (or bind by name) to the interfaces of,
      the Work and Derivative Works thereof.

      "Contribution" shall mean any work of authorship, including
      the original version of the Work and any modifications or additions
      to that Work or Derivative Works thereof, that is intentionally
      submitted to Licensor for inclusion in the Work by the copyright owner
      or by an individual or Legal Entity authorized to submit on behalf of
      the copyright owner. For the purposes of this definition, "submitted"
      means any form of electronic, verbal, or written communication sent
      to the Licensor or its representatives, including but not limited to
      communication on electronic mailing lists, source code control systems,
      and issue tracking systems that are managed by, or on behalf of, the
      Licensor for the purpose of discussing and improving the Work, but
      excluding communication that is conspicuously marked or otherwise
      designated in writing by the copyright owner as "Not a Contribution."

      "Contributor" shall mean Licensor and any individual or Legal Entity
      on behalf of whom a Contribution has been received by Licensor and
      subsequently incorporated within the Work.

   2. Grant of Copyright License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      copyright license to reproduce, prepare Derivative Works of,
      publicly display, publicly perform, sublicense, and distribute the
      Work and such Derivative Works in Source or Object form.

   3. Grant of Patent License. Subject to the terms and conditions of
      this License, each Contributor hereby grants to You a perpetual,
      worldwide, non-exclusive, no-charge, royalty-free, irrevocable
      (except as stated in this section) patent license to make, have made,
      use, offer to sell, sell, import, and otherwise transfer the Work,
      where such license applies only to those patent claims licensable
      by such Contributor that are necessarily infringed by their
      Contribution(s) alone or by combination of their Contribution(s)
      with the Work to which such Contribution(s) was submitted. If You
      institute patent litigation against any entity (including a
      cross-claim or counterclaim in a lawsuit) alleging that the Work
      or a Contribution incorporated within the Work constitutes direct
      or contributory patent infringement, then any patent licenses
      granted to You under this License for that Work shall terminate
      as of the date such litigation is filed.

   4. Redistribution. You may reproduce and distribute copies of the
      Work or Derivative Works thereof in any medium, with or without
      modifications, and in Source or Object form, provided that You
      meet the following conditions:

      (a) You must give any other recipients of the Work or
          Derivative Works a copy of this License; and

      (b) You must cause any modified files to carry prominent notices
          stating that You changed the files; and

      (c) You must retain, in the Source form of any Derivative Works
          that You distribute, all copyright, patent, trademark, and
          attribution notices from the Source form of the Work,
          excluding those notices that do not pertain to any part of
          the Derivative Works; and

      (d) If the Work includes a "NOTICE" text file as part of its
          distribution, then any Derivative Works that You distribute must
          include a readable copy of the attribution notices contained
          within such NOTICE file, excluding those notices that do not
          pertain to any part of the Derivative Works, in at least one
          of the following places: within a NOTICE text file distributed
          as part of the Derivative Works; within the Source form or
          documentation, if provided along with the Derivative Works; or,
          within a display generated by the Derivative Works, if and
          wherever such third-party notices normally appear. The contents
          of the NOTICE file are for informational purposes only and
          do not modify the License. You may add Your own attribution
          notices within Derivative Works that You distribute, alongside
          or as an addendum to the NOTICE text from the Work, provided
          that such additional attribution notices cannot be construed
          as modifying the License.

      You may add Your own copyright statement to Your modifications and
      may provide additional or different license terms and conditions
      for use, reproduction, or distribution of Your modifications, or
      for any such Derivative Works as a whole, provided Your use,
      reproduction, and distribution of the Work otherwise complies with
      the conditions stated in this License.

   5. Submission of Contributions. Unless You explicitly state otherwise,
      any Contribution intentionally submitted for inclusion in the Work
      by You to the Licensor shall be under the terms and conditions of
      this License, without any additional terms or conditions.
      Notwithstanding the above, nothing herein shall supersede or modify
      the terms of any separate license agreement you may have executed
      with Licensor regarding such Contributions.

   6. Trademarks. This License does not grant permission to use the trade
      names, trademarks, service marks, or product names of the Licensor,
      except as required for reasonable and customary use in describing the
      origin of the Work and reproducing the content of the NOTICE file.

   7. Disclaimer of Warranty. Unless required by applicable law or
      agreed to in writing, Licensor provides the Work (and each
      Contributor provides its Contributions) on an "AS IS" BASIS,
      WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or
      implied, including, without limitation, any warranties or conditions
      of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A
      PARTICULAR PURPOSE. You are solely responsible for determining the
      appropriateness of using or redistributing the Work and assume any
      risks associated with Your exercise of permissions under this License.

   8. Limitation of Liability. In no event and under no legal theory,
      whether in tort (including negligence), contract, or otherwise,
      unless required by applicable law (such as deliberate and grossly
      negligent acts) or agreed to in writing, shall any Contributor be
      liable to You for damages, including any direct, indirect, special,
      incidental, or consequential damages of any character arising as a
      result of this License or out of the use or inability to use the
      Work (including but not limited to damages for loss of goodwill,
      work stoppage, computer failure or malfunction, or any and all
      other commercial damages or losses), even if such Contributor
      has been advised of the possibility of such damages.

   9. Accepting Warranty or Additional Liability. While redistributing
      the Work or Derivative Works thereof, You may choose to offer,
      and charge a fee for, acceptance of support, warranty, indemnity,
      or other liability obligations and/or rights consistent with this
      License. However, in accepting such obligations, You may act only
      on Your own behalf and on Your sole responsibility, not on behalf
      of any other Contributor, and only if You agree to indemnify,
      defend, and hold each Contributor harmless for any liability
      incurred by, or claims asserted against, such Contributor by reason
      of your accepting any such warranty or additional liability.

   END OF TERMS AND CONDITIONS

   APPENDIX: How to apply the Apache License to your work.

      To apply the Apache License to your work, attach the following
      boilerplate notice, with the fields enclosed by brackets "[]"
      replaced with your own identifying information. (Don't include
      the brackets!)  The text should be enclosed in the appropriate
      comment syntax for the file format. We also recommend that a
      file or class name and description of purpose be included on the
      same "printed page" as the copyright notice for easier
      identification within third-party archives.

   Copyright [yyyy] [name of copyright owner]

   Licensed under the Apache License, Version 2.0 (the "License");
   you may not use this file except in compliance with the License.
   You may obtain a copy of the License at

       http://www.apache.org/licenses/LICENSE-2.0

   Unless required by applicable law or agreed to in writing, software
   distributed under the License is distributed on an "AS IS" BASIS,
   WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
   See the License for the specific language governing permissions and
   limitations under the License.
```

## SharpZipLib and JetBrains.Annotations (repository only, NuGet dependencies)

The Berth packages have a runtime dependency on the NuGet package SharpZipLib
(https://github.com/icsharpcode/SharpZipLib). JetBrains.Annotations is used at build time only. Neither's files are
copied into a package of this repository. Both are licensed under the MIT License, which their NuGet packages declare;
the license texts come with the packages and their upstream projects.

## xUnit.net (repository only, NuGet dependencies)

The Berth.Xunit and Berth.XunitV3 packages have runtime dependencies on the xUnit.net NuGet packages
xunit.extensibility.execution (which depends on xunit.extensibility.core and xunit.abstractions) and
xunit.v3.extensibility.core (https://github.com/xunit/xunit). None of their files is copied into a package of this
repository. They are licensed under the Apache License, Version 2.0, and the license texts come from the upstream
project.

## Moq and ReflectionMagic (repository only, not packaged)

The tests of the Berth library use the NuGet packages Moq (https://github.com/devlooped/moq), licensed under the BSD
3-Clause License, which depends on Castle.Core (Apache License, Version 2.0), and ReflectionMagic
(https://github.com/ReflectionMagic/ReflectionMagic), licensed under the Apache License, Version 2.0. They are NuGet
dependencies of test projects, and none of their files is part of a package of this repository. The license texts are
in the upstream projects.

## StackExchange.Redis (repository only, not packaged)

The tests of the Berth Redis module use the NuGet package StackExchange.Redis
(https://github.com/StackExchange/StackExchange.Redis), which depends on RESPite of the same project and on Microsoft
packages. All are licensed under the MIT License, which their NuGet packages declare. They are NuGet dependencies of a
test project, and none of their files is part of a package of this repository.

## MongoDB .NET/C# Driver (repository only, not packaged)

The tests of the Berth MongoDb and MongoDbAtlasLocal modules use the NuGet package MongoDB.Driver
(https://github.com/mongodb/mongo-csharp-driver), which depends on MongoDB.Bson of the same project and on DnsClient,
all under the Apache License, Version 2.0; on SharpCompress, ZstdSharp.Port and Microsoft packages, under the MIT
License; and on Snappier, under the BSD 3-Clause License. They are NuGet dependencies of a test project, and none of
their files is part of a package of this repository.

## Couchbase .NET SDK (repository only, not packaged)

The tests of the Berth Couchbase module use the NuGet package CouchbaseNetClient
(https://github.com/couchbase/couchbase-net-client), under the Apache License, Version 2.0. It depends on DnsClient and
the gRPC packages, under the Apache License, Version 2.0; on Google.Protobuf, Google.Api.CommonProtos and Snappier, under
the BSD 3-Clause License; and on Newtonsoft.Json, System.IO.Hashing and Microsoft packages, under the MIT License. They
are NuGet dependencies of a test project, and none of their files is part of a package of this repository.

## DataStax C# Driver for Apache Cassandra (repository only, not packaged)

The tests of the Berth Cassandra module use the NuGet package CassandraCSharpDriver
(https://github.com/datastax/csharp-driver), under the Apache License, Version 2.0. It depends on K4os.Compression.LZ4,
Newtonsoft.Json and Microsoft packages, under the MIT License, and on Microsoft.Extensions.Logging 1.0.0, under the
Microsoft .NET Library license terms that its NuGet package links. They are NuGet dependencies of a test project, and
none of their files is part of a package of this repository.

## ArangoDB .NET Standard driver (repository only, not packaged)

The tests of the Berth ArangoDb module use the NuGet package ArangoDBNetStandard
(https://github.com/ArangoDB-Community/arangodb-net-standard), under the Apache License, Version 2.0. It depends on
Newtonsoft.Json, under the MIT License. They are NuGet dependencies of a test project, and none of their files is part
of a package of this repository.

## RavenDB .NET client (repository only, not packaged)

The tests of the Berth RavenDb module use the NuGet package RavenDB.Client (https://github.com/ravendb/ravendb), under
the MIT License. It depends on Lambda2Js.Signed, Newtonsoft.Json, the Nito.AsyncEx packages and Microsoft packages, all
under the MIT License. They are NuGet dependencies of a test project, and none of their files is part of a package of
this repository.

## Neo4j .NET driver (repository only, not packaged)

The tests of the Berth Neo4j module use the NuGet package Neo4j.Driver
(https://github.com/neo4j/neo4j-dotnet-driver), under the Apache License, Version 2.0. It is a NuGet dependency of a test
project, and none of its files is part of a package of this repository.

## JanusGraph .NET client (repository only, not packaged)

The tests of the Berth JanusGraph module use the NuGet package JanusGraph.Net
(https://github.com/JanusGraph/janusgraph-dotnet), under the Apache License, Version 2.0. It depends on Gremlin.Net,
under the Apache License, Version 2.0; on Polly and Polly.Core, under the BSD 3-Clause License; and on Microsoft
packages, under the MIT License. They are NuGet dependencies of a test project, and none of their files is part of a
package of this repository.

## Kubernetes C# client (repository only, not packaged)

The tests of the Berth K3s module use the NuGet package KubernetesClient
(https://github.com/kubernetes-client/csharp), under the Apache License, Version 2.0. It depends on YamlDotNet, under
the MIT License, and on Fractions, Copyright (c) 2013-2022, Daniel Mueller, under the BSD 2-Clause License. They are
NuGet dependencies of a test project, and none of their files is part of a package of this repository.

## IBM Data Server Provider for .NET (repository only, not packaged)

The tests of the Berth Db2 module use the NuGet packages Net.IBM.Data.Db2, Net.IBM.Data.Db2-lnx and
Net.IBM.Data.Db2-osx, which are not open source: they are licensed under IBM's International Program License Agreement
and license information, the file `Lic_en.txt` of each package, and ask for its acceptance. They are NuGet dependencies
of a test project, and none of their files is part of a package of this repository.

## Consul .NET client (repository only, not packaged)

The tests of the Berth Consul module use the NuGet package Consul (https://github.com/G-Research/consuldotnet), under the
Apache License, Version 2.0. It depends on Newtonsoft.Json, under the MIT License. They are NuGet dependencies of a test
project, and none of their files is part of a package of this repository.

## Google Cloud BigQuery client (repository only, not packaged)

The tests of the Berth BigQuery module use the NuGet package Google.Cloud.BigQuery.V2
(https://github.com/googleapis/google-cloud-dotnet), under the Apache License, Version 2.0, the Google API packages it
depends on, under the same license or the BSD 3-Clause License, and Newtonsoft.Json, under the MIT License. They are
NuGet dependencies of a test project, and none of their files is part of a package of this
repository.

## Google Cloud Bigtable client (repository only, not packaged)

The tests of the Berth Bigtable module use the NuGet package Google.Cloud.Bigtable.Admin.V2
(https://github.com/googleapis/google-cloud-dotnet), under the Apache License, Version 2.0, and the packages it depends
on: the Google API, gRPC and Protocol Buffers packages, under the same license or the BSD 3-Clause License, and
Newtonsoft.Json and Microsoft packages, under the MIT License. They are NuGet dependencies of a test project, and none of their files is part of a package of this repository.

## Google Cloud Firestore client (repository only, not packaged)

The tests of the Berth Firestore module use the NuGet package Google.Cloud.Firestore
(https://github.com/googleapis/google-cloud-dotnet), under the Apache License, Version 2.0, and the packages it depends
on: the Google API, gRPC and Protocol Buffers packages, under the same license or the BSD 3-Clause License, and
Newtonsoft.Json and Microsoft packages, under the MIT License. They are NuGet dependencies of a test project, and none
of their files is part of a package of this repository.

## Google Cloud Pub/Sub client (repository only, not packaged)

The tests of the Berth PubSub module use the NuGet package Google.Cloud.PubSub.V1
(https://github.com/googleapis/google-cloud-dotnet), under the Apache License, Version 2.0, and the packages it depends
on: the Google API, gRPC and Protocol Buffers packages, under the same license or the BSD 3-Clause License, and
Newtonsoft.Json and Microsoft packages, under the MIT License. They are NuGet dependencies of a test project, and none
of their files is part of a package of this repository.

## Google Cloud Storage client (repository only, not packaged)

The tests of the Berth FakeGcsServer module use the NuGet package Google.Cloud.Storage.V1
(https://github.com/googleapis/google-cloud-dotnet), under the Apache License, Version 2.0, and the packages it depends
on: the Google API packages, under the same license or the BSD 3-Clause License, and Newtonsoft.Json
and Microsoft packages, under the MIT License. They are NuGet dependencies of a test project, and none of their files is
part of a package of this repository.

## VaultSharp (repository only, not packaged)

The tests of the Berth Vault module use the NuGet package VaultSharp (https://github.com/rajanadar/VaultSharp), under the
Apache License, Version 2.0. It is a NuGet dependency of a test project, and none of its files is part of a package of
this repository.

## Dapper (repository only, not packaged)

The tests of the Berth.XunitV3 library use the NuGet package Dapper (https://github.com/DapperLib/Dapper), licensed
under the Apache License, Version 2.0, which its NuGet package declares. It is a NuGet dependency of a test project, and
none of its files is part of a package of this repository.

## MySqlConnector (repository only, not packaged)

The tests of the Berth MySql and MariaDb modules use the NuGet package MySqlConnector
(https://github.com/mysql-net/MySqlConnector), licensed under the MIT License, which its NuGet package declares. It is a
NuGet dependency of a test project, and none of its files is part of a package of this repository.

## Microsoft.Data.SqlClient (repository only, not packaged)

The tests of the Berth MsSql module use the NuGet package Microsoft.Data.SqlClient
(https://github.com/dotnet/SqlClient), licensed under the MIT License. It depends on
Microsoft.Data.SqlClient.SNI.runtime, a native library under the Microsoft Software License Terms in the LICENSE.txt of
that package, which are not an open source license. Its other dependencies are Microsoft packages under the MIT License.
These packages are dependencies of a test project only: no package of this repository references or contains them, and
whoever restores or runs the tests accepts those terms.

## Oracle.ManagedDataAccess.Core (repository only, not packaged)

The tests of the Berth Oracle module use the NuGet package Oracle.ManagedDataAccess.Core, under the Oracle Free
Distribution, Hosting, and Use Terms and Conditions in the LICENSE.txt of the package, which are not an open source
license. Its other dependencies are Microsoft packages under the MIT License. These packages are dependencies of a test
project only: no package of this repository references or contains them, and whoever restores or runs the tests accepts
those terms.

## FirebirdSql.Data.FirebirdClient (repository only, not packaged)

The tests of the Berth Firebird module use the NuGet package FirebirdSql.Data.FirebirdClient, under the Initial
Developer's Public License Version 1.0 in the license.txt of the package, a copyleft license that is not permissive. It
is a dependency of a test project only: no package of this repository references or contains it.

## ClickHouse.Driver (repository only, not packaged)

The tests of the Berth ClickHouse module use the NuGet package ClickHouse.Driver, under the MIT License; its
THIRD-PARTY-NOTICES.txt names the code under the MIT and BSD licenses that it includes. It depends on NodaTime, under the
Apache License 2.0, and on Microsoft packages under the MIT License. These packages are dependencies of a test project
only: no package of this repository references or contains them.

## net-questdb-client (repository only, not packaged)

The tests of the Berth QuestDB module use the NuGet package net-questdb-client, under the Apache License 2.0. It is a
dependency of a test project only: no package of this repository references or contains it.

## Elastic.Clients.Elasticsearch (repository only, not packaged)

The tests of the Berth Elasticsearch module use the NuGet package Elastic.Clients.Elasticsearch, which depends on
Elastic.Transport and Elastic.Esql, all under the Apache License 2.0. These packages are dependencies of a test project
only: no package of this repository references or contains them.

## OpenSearch.Client (repository only, not packaged)

The tests of the Berth OpenSearch module use the NuGet package OpenSearch.Client, which depends on OpenSearch.Net, both
under the Apache License 2.0. These packages are dependencies of a test project only: no package of this repository
references or contains them.

## Qdrant.Client (repository only, not packaged)

The tests of the Berth Qdrant module use the NuGet package Qdrant.Client, under the Apache License 2.0. It depends on the
gRPC packages for .NET, under the Apache License 2.0, and on Google.Protobuf, under the BSD 3-Clause License. In these
tests it is a dependency of a test project only.

## ChromaDotNet.Client (repository only, not packaged)

The tests of the Berth Chroma module use the NuGet package ChromaDotNet.Client, under the MIT License. It depends on
Microsoft packages under the MIT License. These packages are dependencies of a test project only: no package of this
repository references or contains ChromaDotNet.Client.

## Microsoft.Playwright (repository only, not packaged)

The tests of the Berth Playwright module use the NuGet package Microsoft.Playwright, under the MIT License, which its
NuGet package declares. The package holds the Playwright driver (playwright-core, Apache License, Version 2.0, with its
NOTICE and ThirdPartyNotices.txt files) and Node.js (MIT License and the licenses of the components in it, in the
LICENSE file beside it), and a build copies them into the test output. It is a dependency of a test project only: no
package of this repository references or contains it.

## Milvus.Client (repository only, not packaged)

The tests of the Berth Milvus module use the NuGet package Milvus.Client, under the Apache License 2.0. The package
metadata names no license; the license is that of the LICENSE file in milvus-io/milvus-sdk-csharp at commit
2ccee694092952ca86c2648e9653863951ea8dc5, which the metadata records. It depends on the gRPC packages for .NET, under
the Apache License 2.0, on Google.Protobuf, under the BSD 3-Clause License, and on Microsoft packages under the MIT
License. In these tests it is a dependency of a test project only.

## InfluxDB.Client (repository only, not packaged)

The tests of the Berth InfluxDB module use the NuGet packages InfluxDB.Client and InfluxDB.Client.Core, under the MIT
License. They depend on CsvHelper (Microsoft Public License or Apache License 2.0), NodaTime,
NodaTime.Serialization.JsonNet and RestSharp (Apache License 2.0), Microsoft.Net.Http.Headers (Apache License 2.0), and
JsonSubTypes, Newtonsoft.Json, System.Reactive and other Microsoft packages (MIT License). These packages are
dependencies of a test project only: no package of this repository references or contains InfluxDB.Client.

## OllamaSharp (repository only, not packaged)

The tests of the Berth Ollama module use the NuGet package OllamaSharp, under the MIT License, Copyright (c) 2024
Andreas Wäscher. It depends on Microsoft.Extensions.AI.Abstractions, under the MIT License. These packages are
dependencies of a test project only: no package of this repository references or contains OllamaSharp.

## Azure client libraries (repository only, not packaged)

The tests of the Berth Azurite module use the NuGet packages Azure.Data.Tables, Azure.Storage.Blobs and
Azure.Storage.Queues, and those of the Lowkey Vault module Azure.Identity, Azure.Security.KeyVault.Certificates and
Azure.Security.KeyVault.Secrets, those of the Event Hubs module Azure.Messaging.EventHubs and those of the Service Bus
module Azure.Messaging.ServiceBus, all under the MIT License. Their dependencies are Microsoft packages under the MIT
License. In these tests they are dependencies of a test project only.

## Microsoft.Azure.Cosmos (repository only, not packaged)

The tests of the Berth Cosmos DB module use the NuGet package Microsoft.Azure.Cosmos, under the MIT License, with its
own ThirdPartyNotice.txt. It contains native Windows libraries, among them the Microsoft Visual C++ runtime, which is
under Microsoft's license terms and is not open source. Its dependencies are Microsoft packages and Newtonsoft.Json under
the MIT License. These packages are dependencies of a test project only: no package of this repository references or
contains Microsoft.Azure.Cosmos.

## Microsoft.Azure.Kusto.Data (repository only, not packaged)

The tests of the Berth Kusto module use the NuGet package Microsoft.Azure.Kusto.Data with
Microsoft.Azure.Kusto.Cloud.Platform and Microsoft.Azure.Kusto.Cloud.Platform.Msal, under the Microsoft Software License
Terms for the Azure Data Explorer SDK in the EULA-agreement.txt of the packages, which are not an open source license.
Their other dependencies are Microsoft packages and Newtonsoft.Json, which declare the MIT License. These packages are
dependencies of a test project only: no package of this repository references or contains them, and whoever restores or
runs the tests accepts those terms.

## AWS SDK for .NET (repository only, not packaged)

The tests of the Berth DynamoDb, Floci and RustFs modules use the NuGet packages AWSSDK.CloudWatchLogs, AWSSDK.DynamoDBv2,
AWSSDK.S3, AWSSDK.SimpleNotificationService and AWSSDK.SQS with their dependency AWSSDK.Core, the AWS SDK for .NET of
Amazon, which declare the Apache License, Version 2.0; the license text is the one given above under Scripts. They are
dependencies of test projects only, and none of their files is copied into a package of this repository.

## Selenium.WebDriver (repository only, not packaged)

The tests of the Berth WebDriver module use the NuGet package Selenium.WebDriver, under the Apache License, Version 2.0,
which its NuGet package declares; the license text is the one given above under Scripts. The package holds the
selenium-manager program with its own notices in selenium-manager-THIRD-PARTY-NOTICES.txt, and a build copies it into
the test output. It is a dependency of a test project only: no package of this repository references or contains it.

## Seq.Api and Seq.Extensions.Logging (repository only, not packaged)

The tests of the Berth Seq module use the NuGet packages Seq.Api and Seq.Extensions.Logging of Datalust, with Seq.Api's
dependency Tavis.UriTemplates, under the Apache License, Version 2.0, which the packages declare; the license text is the
one given above under Scripts. Their other dependencies are Microsoft packages and Newtonsoft.Json, which declare the MIT
License. They are dependencies of a test project only: no package of this repository references or contains them.

## Keycloak.Net.Core (repository only, not packaged)

The tests of the Berth Keycloak module use the NuGet package Keycloak.Net.Core with its dependencies Flurl and
Flurl.Http, under the MIT License, which the packages declare; their other dependencies are Microsoft packages under the
MIT License. They are dependencies of a test project only: no package of this repository references or contains them.

## ToxiproxyNetCore (repository only, not packaged)

The tests of the Berth Toxiproxy module use the NuGet package ToxiproxyNetCore, under the MIT License, which it declares;
its dependency Newtonsoft.Json declares the MIT License too. It is a dependency of a test project only: no package of
this repository references or contains it.

## MailKitLite (repository only, not packaged)

The tests of the Berth Mailpit module use the NuGet package MailKitLite with its dependency MimeKitLite, under the MIT
License, which both declare. They are dependencies of a test project only: no package of this repository references or
contains them.

## Apache.NMS.ActiveMQ (repository only, not packaged)

The tests of the Berth ActiveMq module use the NuGet package Apache.NMS.ActiveMQ with its dependency Apache.NMS, under the
Apache License, Version 2.0, the license file both packages carry, and SharpZipLib, under the MIT License. They are
dependencies of a test project only: no package of this repository references or contains them. The license text is the
one given above under Scripts.

## RabbitMQ.Client (repository only, not packaged)

The tests of the Berth RabbitMq module use the NuGet package RabbitMQ.Client, which declares "Apache-2.0 OR MPL-2.0" and
is used here under the Apache License, Version 2.0; its dependency System.Threading.RateLimiting declares the MIT License.
It is a dependency of a test project only: no package of this repository references or contains it. The license text is
the one given above under Scripts.

## Confluent.Kafka (repository only, not packaged)

The tests of the Berth Kafka and Redpanda modules use the NuGet packages Confluent.Kafka, Confluent.SchemaRegistry and
Confluent.SchemaRegistry.Serdes.Json, under the Apache License, Version 2.0, which they declare. Their dependencies are
librdkafka.redist (BSD-2-Clause, with the licences of the libraries it bundles in its file LICENSES.txt), NJsonSchema,
Namotion.Reflection and Newtonsoft.Json (MIT License) and Microsoft.Extensions packages (MIT License). They are
dependencies of a test project only: no package of this repository references or contains them.

## DotPulsar (repository only, not packaged)

The tests of the Berth Pulsar module use the NuGet package DotPulsar, under the Apache License, Version 2.0, which it
declares. Its dependencies are Google.Protobuf (BSD-3-Clause) and Microsoft.Extensions.ObjectPool (MIT License). They are
dependencies of a test project only: no package of this repository references or contains them.

## NATS.Net (repository only, not packaged)

The tests of the Berth Nats module use the NuGet package NATS.Net with the NATS.Client.* packages and NATS.NKeys that it
depends on, all under the Apache License, Version 2.0, which they declare. It is a dependency of a test project only: no
package of this repository references or contains it. The license text is the one given above under Scripts.

## MQTTnet (repository only, not packaged)

The tests of the Berth Mosquitto module use the NuGet package MQTTnet, under the MIT License, the license file it
carries. It is a dependency of a test project only: no package of this repository references or contains it.

## KurrentDB.Client (repository only, not packaged)

The tests of the Berth KurrentDb module use the NuGet package KurrentDB.Client, under the Apache License, Version 2.0, the
license file it carries. Its dependencies are under the Apache License, Version 2.0 (Grpc packages, OpenTelemetry.Api),
BSD-3-Clause (Google.Protobuf, Google.Api.CommonProtos) and the MIT License (Microsoft.Extensions packages). They are
dependencies of a test project only: no package of this repository references or contains them.

## Temporalio (repository only, not packaged)

The tests of the Berth Temporal module use the NuGet package Temporalio, under the MIT License, which it declares; it
carries a native library built from the Temporal SDK core. Its dependencies are NexusRpc (MIT License), Google.Protobuf
(BSD-3-Clause) and Microsoft.Extensions.Logging.Abstractions. They are dependencies of a test project only: no package of
this repository references or contains them.

## .NET libraries of the SSH packages (repository only, not packaged)

Some SSH packages depend on Microsoft.Extensions.DependencyInjection, Microsoft.Extensions.DependencyInjection.Abstractions,
Microsoft.Extensions.Hosting.Abstractions, Microsoft.Extensions.Logging.Abstractions and Microsoft.Extensions.Options
(https://github.com/dotnet/dotnet). They are NuGet dependencies, and none of their files is copied into a package of this
repository. These libraries, and the .NET libraries they depend on, are licensed under the MIT License, which their NuGet
packages declare; the license text is in the upstream repository.

## BouncyCastle.Cryptography (repository only, NuGet dependency)

The package GoldBull.Ssh.Algorithms.BouncyCastle has a runtime dependency on the NuGet package BouncyCastle.Cryptography
(https://github.com/bcgit/bc-csharp), and a sample of this repository takes it too. None of its files is copied into a
package of this repository. It is licensed under the MIT License, which its NuGet package declares; the license text comes
with the package and its upstream project.

## Lumeo (repository only, not packaged)

The user interface is built on the Blazor component library Lumeo (https://github.com/Brain2k-0005/Lumeo): the packages
Lumeo, Lumeo.Charts, Lumeo.CodeEditor and Lumeo.Flow. They are NuGet dependencies, and none of their files is copied into
a package of this repository. Lumeo is licensed under the MIT License, which its NuGet packages declare; the license text
is in the upstream repository.

## Material Symbols icon pack (repository only, not packaged)

The icons come from the NuGet package Lumeo.Icons.MaterialSymbols, which holds the Material Symbols of Google. It is a
NuGet dependency, and none of its icons is copied into a package of this repository. The package is licensed under the
Apache License, Version 2.0, and carries its own notice file; the license text is the one given above under Scripts.

## Cronos (repository only, not packaged)

The workflow engine reads cron expressions with the library Cronos (https://github.com/HangfireIO/Cronos), Copyright (c)
2017 Hangfire OÜ. It is a NuGet dependency, and none of its files is copied into a package of this repository. Cronos is
licensed under the MIT License, which its NuGet package declares and whose text it carries.

## Polly (repository only, not packaged)

The HTTP resilience of some packages comes from the NuGet package Microsoft.Extensions.Http.Resilience (MIT), which
depends on the library Polly (https://github.com/App-vNext/Polly), Copyright (c) 2024, App vNext: the packages
Polly.Core, Polly.Extensions and Polly.RateLimiting. They are NuGet dependencies, and none of their files is copied into
a package of this repository. They are licensed under the BSD 3-Clause License, which their NuGet packages declare; the
license text is in the upstream repository.

## MailKit (repository only, not packaged)

The MailKit sender of the workflow mail steps uses the library MailKit (https://github.com/jstedfast/MailKit), which
depends on the library MimeKit (https://github.com/jstedfast/MimeKit), as the package MimeKit.Core, both Copyright (c)
.NET Foundation and Contributors. For target frameworks that do not include it, they also use the package
System.Formats.Asn1 (https://github.com/dotnet/dotnet), Copyright (c) Microsoft Corporation. All three are NuGet
dependencies, and none of their files is copied into a package of this repository. They are licensed under the MIT
License, which their NuGet packages declare; the license text is in the upstream repositories.

## FluentFTP (repository only, not packaged)

The workflow FTP steps use the library FluentFTP (https://github.com/robinrodricks/FluentFTP), Copyright (c) 2015 Robin
Rodricks and FluentFTP Contributors. It is a NuGet dependency with no package dependencies of its own, and none of its
files is copied into a package of this repository. It is licensed under the MIT License, which its NuGet package declares
and whose text it carries.

## ntc-templates test fixtures (repository only, not packaged)

The directory test/nettiller/Templates/TextExtract/Fixtures holds 112 .raw device-output files and 112 .yml expected-record files copied
from the tests/ tree of ntc-templates (https://github.com/networktocode/ntc-templates), version v9.3.0, unmodified except
that one container name in the linux/pct_list pair is replaced with an invented one. They are used only by the repository's test projects and are not part of any package. ntc-templates is licensed under the Apache
License, Version 2.0; its upstream LICENSE file is kept beside the fixtures and the full license text is reproduced in the
ntc-templates section above.

The file test/nettiller/Drivers/Cisco/CiscoTemplateSamples.cs repeats four of those device outputs, with their records, as
C# literals. It is used only by the tests of the Cisco package. Those parts are under the same license, as its header says;
the rest of the file is under this repository's license.

The files of test/foundation/TextExtract/Conformance/Golden are generated from the converted templates and quote their
patterns, so the same license applies to what they quote. They too are used only by the test projects.

## NIST ACVP-Server test vectors (repository only, not packaged)

The directory test/ssh/Protocol/Vectors/AesGcm/NistAcvp holds the AES-GCM files prompt.json and expectedResults.json of
the repository usnistgov/ACVP-Server, unmodified. The National Institute of Standards and Technology is their source. They
are used only by the repository's test projects and are not part of any package. The SOURCE.md file beside them records
the commit and reproduces the licence notice of that repository.

## Wycheproof test vectors (repository only, not packaged)

The directory test/ssh/Protocol/Vectors/AesGcm/Wycheproof holds the file aes_gcm_test.json of Wycheproof
(https://github.com/C2SP/wycheproof), unmodified. It is used only by the repository's test projects and is not part of any
package. Wycheproof is licensed under the Apache License, Version 2.0; its upstream LICENSE file is kept beside the file,
and the full license text is also reproduced in the ntc-templates section above.
