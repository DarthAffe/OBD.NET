using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using OBD.NET.Commands;

namespace OBD.NET.Tests.Commands;

[TestClass]
public class PidsAllTests
{
    #region Methods

    [TestMethod]
    public void Contains_every_defined_pid()
    {
        Pid[] definedPids = [.. typeof(Pids).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => field.GetValue(null)).OfType<Pid>().OrderBy(pid => pid.Id)];

        Assert.IsNotEmpty(definedPids);
        CollectionAssert.AreEqual(definedPids, Pids.All.ToArray());
    }

    [TestMethod]
    public void Contains_every_number_only_once()
        => CollectionAssert.AllItemsAreUnique(Pids.All.Select(pid => pid.Id).ToArray());

    [TestMethod]
    public void Contains_every_name_only_once()
        => CollectionAssert.AllItemsAreUnique(Pids.All.Select(pid => pid.Name).ToArray());

    [TestMethod]
    public void Is_created_only_once()
    {
        IReadOnlyList<Pid> first = Pids.All;
        IReadOnlyList<Pid> second = Pids.All;

        Assert.AreSame(first, second);
    }

    #endregion
}