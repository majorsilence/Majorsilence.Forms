using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Majorsilence.Forms;
using Majorsilence.Forms.Media.BrowserTests;

// wwwroot/main.js passes the page's address, whose query says where the other servers are.
var page = new Uri (args.First ());

await Application.RunBrowserAsync (() => {
    var form = new Form ();
    form.Shown += async (_, _) => await new Cases (form, page).Run ();
    return form;
});
