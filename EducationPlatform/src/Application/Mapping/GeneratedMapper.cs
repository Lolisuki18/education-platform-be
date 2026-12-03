using System.Collections;
using System.Collections.Concurrent;
using Application.Results;
using Domain.AcademicManagement.Aggregate;
using Domain.AcademicManagement.Entity;
using Domain.CourseManagement.Aggregate;
using Domain.CourseManagement.Entity;
using Domain.EnrollmentManagement.Aggregate;
using Domain.IdentityManagement.Aggregate;
using Domain.OrderManagement.Aggregate;

namespace Application.Mapping
{
    /// <summary>
    /// <see cref="IMapper"/> over the generated mappings: finds the generated method for (source type, destination type)
    /// in a table built once, and maps collections element by element. A pair without a mapping fails loudly
    /// instead of returning an empty object.
    /// </summary>
    public sealed class GeneratedMapper : IMapper
    {
        private static readonly Dictionary<(Type Source, Type Destination), Func<object, object>> Maps = Build();

        // One closed-generic list factory per element type, found once
        private static readonly ConcurrentDictionary<Type, Func<IEnumerable<object>, object>> ListFactories = new();

        public TDestination Map<TDestination>(object source)
        {
            ArgumentNullException.ThrowIfNull(source);
            return (TDestination)Map(source, typeof(TDestination));
        }

        private static object Map(object source, Type destination)
        {
            if (TryGetElementType(destination, out var elementType) && source is IEnumerable items && source is not string)
            {
                var mapped = items.Cast<object>().Select(item => Map(item, elementType));
                return ListFactories.GetOrAdd(elementType, CreateListFactory)(mapped);
            }

            for (var type = source.GetType(); type != null; type = type.BaseType)
            {
                if (Maps.TryGetValue((type, destination), out var map))
                    return map(source);
            }

            throw new InvalidOperationException($"No mapping from {source.GetType().Name} to {destination.Name}. Declare it in {nameof(ApplicationMapper)}.");
        }

        private static bool TryGetElementType(Type type, out Type elementType)
        {
            elementType = null!;

            if (!type.IsGenericType)
                return false;

            var definition = type.GetGenericTypeDefinition();
            if (definition == typeof(List<>) || definition == typeof(IEnumerable<>) || definition == typeof(IList<>)
                || definition == typeof(IReadOnlyList<>) || definition == typeof(IReadOnlyCollection<>) || definition == typeof(ICollection<>))
            {
                elementType = type.GetGenericArguments()[0];
                return true;
            }

            return false;
        }

        private static Func<IEnumerable<object>, object> CreateListFactory(Type elementType)
        {
            var method = typeof(GeneratedMapper).GetMethod(nameof(ToList), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .MakeGenericMethod(elementType);
            return (Func<IEnumerable<object>, object>)Delegate.CreateDelegate(typeof(Func<IEnumerable<object>, object>), method);
        }

        private static object ToList<T>(IEnumerable<object> items) => items.Cast<T>().ToList();

        private static Dictionary<(Type, Type), Func<object, object>> Build()
        {
            var maps = new Dictionary<(Type, Type), Func<object, object>>();

            void Add<TSource, TDestination>(Func<TSource?, TDestination?> map) where TDestination : notnull =>
                maps[(typeof(TSource), typeof(TDestination))] = source => map((TSource)source)!;

            Add<User, UserDTO>(ApplicationMapper.ToDto);
            Add<Subject, SubjectDTO>(ApplicationMapper.ToDto);
            Add<Grade, GradeDTO>(ApplicationMapper.ToDto);
            Add<DefaultLesson, DefaultLessonDTO>(ApplicationMapper.ToDto);
            Add<Order, OrderDTO>(ApplicationMapper.ToDto);
            Add<Coupon, CouponDTO>(ApplicationMapper.ToDto);
            Add<Course, CourseDTO>(ApplicationMapper.ToDto);
            Add<Course, CourseDetailDTO>(ApplicationMapper.ToDetailDto);
            Add<CourseReview, CourseReviewDTO>(ApplicationMapper.ToDto);
            Add<Complaint, ComplaintDTO>(ApplicationMapper.ToDto);
            Add<Complaint, ComplaintDetailDTO>(ApplicationMapper.ToDetailDto);
            Add<Enrollment, EnrollmentDTO>(ApplicationMapper.ToDto);
            Add<Enrollment, EnrollmentDetailDTO>(ApplicationMapper.ToDetailDto);
            Add<Policy, PolicyDTO>(ApplicationMapper.ToDto);

            return maps;
        }
    }
}
